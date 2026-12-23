using Mono.Cecil;
using Mono.Cecil.Cil;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// restore converted.dll out.dll: undoes the conversion in the compiled code, so inspect's compare can be asked whether
    /// anything else changed. Each "call ref T get_x()" with what uses the reference becomes the load, store or address of a
    /// static field x again; the CrewState and SessionState classes' first values go back into the static constructors; the
    /// properties, those classes and Crews go. If the restored build equals the old one, the converted mod does the same as long as
    /// (1) there is one crew, so Mine and Lasting are the same objects from the start to the end, and (2) no first value depends on
    /// when it is made (the start command asks that).
    /// restore plain.dll out.dll on the old build only writes it with the same branch forms.
    /// </summary>
    internal static class Restore
    {
        private sealed class Facade { public FieldDefinition Static; public bool Ref; }

        private static int unclear, changed, wrong;

        public static int Run(string[] args)
        {
            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0])));
            foreach (var d in args.Skip(2)) { resolver.AddSearchDirectory(d); }
            var module = ModuleDefinition.ReadModule(args[0], new ReaderParameters { AssemblyResolver = resolver });
            var facades = new Dictionary<string, Facade>();
            var direct = new Dictionary<string, FieldDefinition>();
            var slots = new HashSet<int>();
            var states = module.GetTypes().Where(t => t.Name is "CrewState" or "SessionState" && t.BaseType?.Name == "ModuleState").ToList();
            foreach (var state in states)
            {
                var owner = state.DeclaringType;
                var mine = owner.Methods.First(m => m.Name == Way(state)).Body.Instructions.ToList();
                int slot = (int)state.Fields.First(f => f.Name == "Slot").Constant;
                if (mine.Count != 5 || (mine[0].Operand as FieldReference)?.Name != "Now" || Number(mine[1]) != slot || mine[2].OpCode != OpCodes.Ldelem_Ref || (mine[3].Operand as GenericInstanceMethod)?.GenericArguments[0].Resolve() != state || !slots.Add(slot)) { wrong++; Console.WriteLine($"wrong {owner.FullName}.{Way(state)}"); }
                foreach (var f in state.Fields.Where(f => !f.IsLiteral).ToList())
                {
                    var property = owner.Properties.FirstOrDefault(p => p.Name == f.Name);
                    // Declared under #if for the other side only: its place in CrewState stays empty here.
                    if (property == null) { Console.WriteLine($"not in this build: {owner.Name}.{f.Name}"); continue; }
                    bool facade = property.SetMethod == null && !IsAuto(property, f);
                    var attributes = FieldAttributes.Static | (f.IsInitOnly ? FieldAttributes.InitOnly : 0) | (facade ? (FieldAttributes)((int)property.GetMethod.Attributes & 7) : FieldAttributes.Private);
                    var made = new FieldDefinition(facade ? f.Name : $"<{f.Name}>k__BackingField", attributes, f.FieldType);
                    owner.Fields.Add(made);
                    direct[state.FullName + "::" + f.Name] = made;
                    if (facade) { Right(property.GetMethod, f); }
                    if (facade) { facades[property.GetMethod.FullName] = new Facade { Static = made, Ref = property.GetMethod.ReturnType is ByReferenceType or RequiredModifierType }; }
                }
            }
            foreach (var body in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).Select(m => m.Body)) { Spelled(body); }
            foreach (var type in module.GetTypes().ToList())
            {
                foreach (var method in type.Methods.Where(m => m.HasBody && !facades.ContainsKey(m.FullName) && !IsWay(m.Name) && !states.Contains(m.DeclaringType)))
                {
                    int before = changed;
                    Uses(method, facades);
                    if (changed != before) { Temporaries(method.Body); }
                    Accessors(method, direct);
                }
            }
            foreach (var state in states) { FirstValues(state, direct); }
            foreach (var state in states)
            {
                var owner = state.DeclaringType;
                foreach (var property in owner.Properties.Where(p => p.GetMethod != null && (p.GetMethod.Name == Way(state) || facades.ContainsKey(p.GetMethod.FullName))).ToList()) { owner.Methods.Remove(property.GetMethod); owner.Properties.Remove(property); }
                foreach (var property in owner.Properties.Where(p => state.Fields.Any(f => f.Name == p.Name)))
                {
                    // The compiler marks the accessors of "{ get; set; }".
                    foreach (var accessor in new[] { property.GetMethod, property.SetMethod }.Where(m => m != null)) { Mark(module, accessor); }
                }
                owner.NestedTypes.Remove(state);
            }
            foreach (var own in module.Types.Where(t => t.Name is "Crews" or "ModuleState").ToList()) { module.Types.Remove(own); }
            // Both builds with long branches only: their short forms depend on distances.
            foreach (var body in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).Select(m => m.Body)) 
            {
                foreach (var i in body.Instructions)
                {
                    i.OpCode = Long(i.OpCode);
                    // [CallerFilePath]: the build folder's name isn't the mod's.
                    int at = i.Operand is string s ? s.IndexOf(@"\tools\work\src_", StringComparison.Ordinal) : -1;
                    if (at >= 0) { i.Operand = ((string)i.Operand).Substring(at); }
                }
            }
            module.Write(args[1]);
            Console.WriteLine($"RESTORE classes={states.Count} fields={direct.Count} (by reference {facades.Count(f => f.Value.Ref)}, by value {facades.Count(f => !f.Value.Ref)}, own accessors {direct.Count - facades.Count}) unclear uses={unclear} wrong properties={wrong}");
            return wrong + unclear == 0 ? 0 : 1;
        }

        private static int Number(Instruction i) => i.OpCode.Code switch { Code.Ldc_I4 => (int)i.Operand, Code.Ldc_I4_S => (sbyte)i.Operand, >= Code.Ldc_I4_0 and <= Code.Ldc_I4_8 => i.OpCode.Code - Code.Ldc_I4_0, _ => -1 };

        /// <summary>The property gives its own field, not a neighbour's.</summary>
        private static void Right(MethodDefinition getter, FieldDefinition field)
        {
            var il = getter.Body.Instructions;
            if (il.Count == 3 && il[0].Operand is MethodReference way && way.Name == Way(field.DeclaringType) && il[1].Operand is FieldReference f && f.Resolve() == field && il[2].OpCode == OpCodes.Ret) { return; }
            wrong++;
            Console.WriteLine($"wrong {getter.FullName}");
        }

        /// <summary>The property that leads to the object: Mine to CrewState, Lasting to SessionState.</summary>
        private static string Way(TypeDefinition state) => state.Name == "SessionState" ? "get_Lasting" : "get_Mine";
        private static bool IsWay(string name) => name is "get_Mine" or "get_Lasting";

        /// <summary>"{ get; }" became "=> Mine.X" like a readonly field: told apart by the object's field being readonly.</summary>
        private static bool IsAuto(PropertyDefinition property, FieldDefinition field) => property.GetMethod.ReturnType is not ByReferenceType && property.GetMethod.ReturnType is not RequiredModifierType && !field.IsInitOnly;

        private static void Mark(ModuleDefinition module, MethodDefinition accessor)
        {
            if (accessor.CustomAttributes.Any(a => a.AttributeType.Name == "CompilerGeneratedAttribute")) { return; }
            var known = module.GetTypes().SelectMany(t => t.CustomAttributes).First(a => a.AttributeType.Name == "CompilerGeneratedAttribute");
            accessor.CustomAttributes.Add(new CustomAttribute(known.Constructor));
        }

        /// <summary>call get_x, and whatever takes the reference (or value) it gives.</summary>
        private static void Uses(MethodDefinition method, Dictionary<string, Facade> facades)
        {
            var body = method.Body;
            var il = body.GetILProcessor();
            // x ??= y and a chain keep the reference in a local: asked again at each use instead (one crew: the same field).
            foreach (var call in body.Instructions.Where(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference m && facades.TryGetValue(m.FullName, out var f) && f.Ref && i.Next.OpCode == OpCodes.Stloc).ToList())
            {
                var kept = (VariableDefinition)call.Next.Operand;
                var i = call.Next.Next;
                for (; i != null && !(i.OpCode == OpCodes.Stloc && i.Operand == kept); i = i.Next) { if (i.OpCode == OpCodes.Ldloc && i.Operand == kept) { i.OpCode = OpCodes.Call; i.Operand = call.Operand; } }
                Remove(il, body, call.Next);
                Remove(il, body, call);
                changed++;
            }
            while (true)
            {
                var call = body.Instructions.FirstOrDefault(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference m && facades.ContainsKey(m.FullName));
                if (call == null) { return; }
                var facade = facades[((MethodReference)call.Operand).FullName];
                changed++;
                if (!facade.Ref) { Become(call, OpCodes.Ldsfld, facade.Static); continue; }
                var user = User(method, call);
                if (user != null && IsLoad(user.OpCode) && user == call.Next) { Become(call, OpCodes.Ldsfld, facade.Static); Remove(il, body, user); continue; }
                if (user != null && IsStore(user.OpCode)) { Become(user, OpCodes.Stsfld, facade.Static); Remove(il, body, call); continue; }
                if (user != null && user.OpCode == OpCodes.Dup && user == call.Next)
                {
                    // x += y: the reference twice, read through the upper, written through the lower.
                    var read = user.Next;
                    var write = User(method, call, user);
                    if (IsLoad(read.OpCode) && write != null && IsStore(write.OpCode))
                    {
                        Become(write, OpCodes.Stsfld, facade.Static);
                        Become(call, OpCodes.Ldsfld, facade.Static);
                        Remove(il, body, read);
                        Remove(il, body, user);
                        continue;
                    }
                }
                if (user == null || user.OpCode == OpCodes.Dup || user.OpCode == OpCodes.Stloc || user.OpCode.Name.StartsWith("stloc")) { unclear++; Console.WriteLine($"unclear {method.FullName}: {user}"); }
                Become(call, OpCodes.Ldsflda, facade.Static);
            }
        }

        /// <summary>
        /// A value stored through a reference and used again waits in a local ("dup; stloc t; stsfld x; ldloc t"); stored into a
        /// static field it waits on the stack ("dup; stsfld x"). Likewise "y = x++". The locals nobody uses any more go.
        /// </summary>
        private static void Temporaries(MethodBody body)
        {
            var il = body.GetILProcessor();
            bool again = true;
            while (again)
            {
                again = false;
                foreach (var i in body.Instructions.ToList())
                {
                    if (i.OpCode == OpCodes.Dup && i.Next?.OpCode == OpCodes.Stloc && i.Next.Next?.OpCode == OpCodes.Stsfld && i.Next.Next.Next is Instruction back && back.OpCode == OpCodes.Ldloc && back.Operand == i.Next.Operand && Once(body, back, i.Next))
                    {
                        Remove(il, body, back);
                        Remove(il, body, i.Next);
                        again = true;
                        break;
                    }
                    // ++x used as a value: "stloc t; ldloc t; stsfld x; ldloc t".
                    if (i.OpCode == OpCodes.Stloc && i.Next?.OpCode == OpCodes.Ldloc && i.Next.Operand == i.Operand && i.Next.Next?.OpCode == OpCodes.Stsfld && i.Next.Next.Next is Instruction then && then.OpCode == OpCodes.Ldloc && then.Operand == i.Operand && Once(body, then, i))
                    {
                        Remove(il, body, then);
                        Remove(il, body, i.Next);
                        i.OpCode = OpCodes.Dup;
                        i.Operand = null;
                        again = true;
                        break;
                    }
                    if (i.OpCode == OpCodes.Stloc && i.Previous?.OpCode == OpCodes.Ldsfld && i.Next?.OpCode == OpCodes.Ldloc && i.Next.Operand == i.Operand)
                    {
                        var end = i.Next.Next;
                        while (end != null && end.OpCode != OpCodes.Stsfld && end.OpCode.FlowControl == FlowControl.Next) { end = end.Next; }
                        if (end?.OpCode == OpCodes.Stsfld && end.Operand == i.Previous.Operand && end.Next?.OpCode == OpCodes.Ldloc && end.Next.Operand == i.Operand && Once(body, end.Next, i, i.Next))
                        {
                            Remove(il, body, end.Next);
                            Remove(il, body, i.Next);
                            i.OpCode = OpCodes.Dup;
                            i.Operand = null;
                            again = true;
                            break;
                        }
                    }
                }
            }
            foreach (var v in body.Variables.Where(v => !body.Instructions.Any(i => i.Operand == v)).ToList()) { body.Variables.Remove(v); }
        }

        /// <summary>The value in the local isn't read again after <paramref name="last"/> before the local is set anew.</summary>
        private static bool Once(MethodBody body, Instruction last, params Instruction[] mine)
        {
            var v = last.Operand;
            for (var i = last.Next; i != null; i = i.Next)
            {
                if (i.Operand != v) { continue; }
                return i.OpCode == OpCodes.Stloc;
            }
            return true;
        }

        /// <summary>ldloc.0, ldloc.s … as ldloc with its variable, in both builds alike.</summary>
        private static void Spelled(MethodBody body)
        {
            foreach (var i in body.Instructions)
            {
                switch (i.OpCode.Code)
                {
                    case Code.Ldloc_0 or Code.Ldloc_1 or Code.Ldloc_2 or Code.Ldloc_3: i.Operand = body.Variables[i.OpCode.Code - Code.Ldloc_0]; i.OpCode = OpCodes.Ldloc; break;
                    case Code.Stloc_0 or Code.Stloc_1 or Code.Stloc_2 or Code.Stloc_3: i.Operand = body.Variables[i.OpCode.Code - Code.Stloc_0]; i.OpCode = OpCodes.Stloc; break;
                    case Code.Ldloc_S: i.OpCode = OpCodes.Ldloc; break;
                    case Code.Stloc_S: i.OpCode = OpCodes.Stloc; break;
                    case Code.Ldloca_S: i.OpCode = OpCodes.Ldloca; break;
                }
            }
        }

        /// <summary>The instruction that takes the value <paramref name="push"/> leaves; <paramref name="skip"/>: a dup that took it and gave it back.</summary>
        private static Instruction User(MethodDefinition method, Instruction push, Instruction skip = null)
        {
            var depth = Depths(method.Body);
            int at = depth[push] - Pops(push);
            var i = skip?.Next ?? push.Next;
            for (; i != null; i = i.Next)
            {
                if (!depth.TryGetValue(i, out int before)) { continue; }
                if (before <= at) { return null; }
                if (before - Pops(i) <= at) { return i; }
            }
            return null;
        }

        /// <summary>How much is on the stack before each instruction.</summary>
        private static Dictionary<Instruction, int> Depths(MethodBody body)
        {
            var depth = new Dictionary<Instruction, int>();
            var open = new Stack<(Instruction, int)>();
            open.Push((body.Instructions[0], 0));
            foreach (var h in body.ExceptionHandlers)
            {
                open.Push((h.HandlerStart, h.HandlerType is ExceptionHandlerType.Catch or ExceptionHandlerType.Filter ? 1 : 0));
                if (h.FilterStart != null) { open.Push((h.FilterStart, 1)); }
            }
            while (open.Count > 0)
            {
                var (i, d) = open.Pop();
                while (i != null && !depth.ContainsKey(i))
                {
                    depth[i] = d;
                    int after = d - Pops(i) + Pushes(i);
                    if (i.Operand is Instruction target) { open.Push((target, i.OpCode.Code is Code.Leave or Code.Leave_S ? 0 : after)); }
                    else if (i.Operand is Instruction[] targets) { foreach (var t in targets) { open.Push((t, after)); } }
                    if (i.OpCode.FlowControl is FlowControl.Branch or FlowControl.Return or FlowControl.Throw) { break; }
                    d = after;
                    i = i.Next;
                }
            }
            return depth;
        }

        private static int Pops(Instruction i)
        {
            if (i.OpCode == OpCodes.Dup) { return 1; }
            if (i.OpCode == OpCodes.Ret) { return 0; }
            if (i.Operand is IMethodSignature m && i.OpCode.FlowControl == FlowControl.Call) { return m.Parameters.Count + (m.HasThis && i.OpCode != OpCodes.Newobj ? 1 : 0) + (i.OpCode == OpCodes.Calli ? 1 : 0); }
            switch (i.OpCode.StackBehaviourPop)
            {
                case StackBehaviour.Pop0: return 0;
                case StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref: return 1;
                case StackBehaviour.Pop1_pop1 or StackBehaviour.Popi_pop1 or StackBehaviour.Popi_popi or StackBehaviour.Popi_popi8 or StackBehaviour.Popi_popr4 or StackBehaviour.Popi_popr8 or StackBehaviour.Popref_pop1 or StackBehaviour.Popref_popi: return 2;
                case StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_popi or StackBehaviour.Popref_popi_popi8 or StackBehaviour.Popref_popi_popr4 or StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref: return 3;
                default: return 0;
            }
        }

        private static int Pushes(Instruction i)
        {
            if (i.OpCode == OpCodes.Dup) { return 2; }
            if (i.OpCode == OpCodes.Newobj) { return 1; }
            if (i.Operand is IMethodSignature m && i.OpCode.FlowControl == FlowControl.Call) { return m.ReturnType.FullName.StartsWith("System.Void") ? 0 : 1; }
            switch (i.OpCode.StackBehaviourPush)
            {
                case StackBehaviour.Push0: return 0;
                case StackBehaviour.Push1_push1: return 2;
                default: return 1;
            }
        }

        private static bool IsLoad(OpCode o) => o.Name.StartsWith("ldind") || o == OpCodes.Ldobj;
        private static bool IsStore(OpCode o) => o.Name.StartsWith("stind") || o == OpCodes.Stobj;

        private static void Become(Instruction i, OpCode code, FieldReference field) { i.OpCode = code; i.Operand = field; }

        /// <summary>Takes an instruction out; what jumped to it goes on at the next.</summary>
        private static void Remove(ILProcessor il, MethodBody body, Instruction gone)
        {
            var next = gone.Next;
            foreach (var i in body.Instructions)
            {
                if (i.Operand == gone) { i.Operand = next; }
                else if (i.Operand is Instruction[] targets) { for (int k = 0; k < targets.Length; k++) { if (targets[k] == gone) { targets[k] = next; } } }
            }
            foreach (var h in body.ExceptionHandlers)
            {
                if (h.TryStart == gone) { h.TryStart = next; }
                if (h.TryEnd == gone) { h.TryEnd = next; }
                if (h.HandlerStart == gone) { h.HandlerStart = next; }
                if (h.HandlerEnd == gone) { h.HandlerEnd = next; }
                if (h.FilterStart == gone) { h.FilterStart = next; }
            }
            il.Remove(gone);
        }

        /// <summary>call get_Mine; …; ldfld / stfld CrewState::X (the accessors of a property that was "{ get; set; }").</summary>
        private static void Accessors(MethodDefinition method, Dictionary<string, FieldDefinition> direct)
        {
            var body = method.Body;
            var il = body.GetILProcessor();
            foreach (var use in body.Instructions.Where(i => i.Operand is FieldReference f && direct.ContainsKey(f.DeclaringType.FullName + "::" + f.Name)).ToList())
            {
                var field = (FieldReference)use.Operand;
                var mine = use.OpCode == OpCodes.Stfld ? use.Previous.Previous : use.Previous;
                if (mine?.Operand is not MethodReference way || !IsWay(way.Name)) { unclear++; Console.WriteLine($"unclear {method.FullName}: {use}"); continue; }
                Remove(il, body, mine);
                Become(use, use.OpCode == OpCodes.Stfld ? OpCodes.Stsfld : use.OpCode == OpCodes.Ldflda ? OpCodes.Ldsflda : OpCodes.Ldsfld, direct[field.DeclaringType.FullName + "::" + field.Name]);
            }
        }

        /// <summary>ldarg.0; …; stfld x in CrewState's constructor becomes …; stsfld x in the class's static constructor.</summary>
        private static void FirstValues(TypeDefinition state, Dictionary<string, FieldDefinition> direct)
        {
            var from = state.Methods.First(m => m.IsConstructor && !m.IsStatic).Body;
            var end = from.Instructions.First(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference { Name: ".ctor" } m && m.DeclaringType.Name == "ModuleState").Previous;
            var owner = state.DeclaringType;
            var first = from.Instructions.TakeWhile(i => i != end).ToList();
            if (first.Count == 0) { return; }
            var to = owner.Methods.FirstOrDefault(m => m.IsConstructor && m.IsStatic);
            if (to == null)
            {
                to = new MethodDefinition(".cctor", MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, owner.Module.TypeSystem.Void);
                to.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
                owner.Methods.Add(to);
            }
            // The start of each value: the "this" its store takes.
            var depth = Depths(from);
            foreach (var start in first.Where(i => i.OpCode == OpCodes.Ldarg_0 && depth[i] == 0).ToList()) { Remove(from.GetILProcessor(), from, start); first.Remove(start); }
            foreach (var i in first)
            {
                if (i.OpCode == OpCodes.Stfld && i.Operand is FieldReference f && direct.TryGetValue(f.DeclaringType.FullName + "::" + f.Name, out var field)) { Become(i, OpCodes.Stsfld, field); }
            }
            foreach (var v in from.Variables) { to.Body.Variables.Add(v); }
            int at = 0;
            foreach (var i in first) { from.Instructions.Remove(i); to.Body.Instructions.Insert(at++, i); }
        }

        private static OpCode Long(OpCode o) => o.Code switch
        {
            Code.Br_S => OpCodes.Br, Code.Brfalse_S => OpCodes.Brfalse, Code.Brtrue_S => OpCodes.Brtrue, Code.Beq_S => OpCodes.Beq, Code.Bge_S => OpCodes.Bge, Code.Bgt_S => OpCodes.Bgt,
            Code.Ble_S => OpCodes.Ble, Code.Blt_S => OpCodes.Blt, Code.Bne_Un_S => OpCodes.Bne_Un, Code.Bge_Un_S => OpCodes.Bge_Un, Code.Bgt_Un_S => OpCodes.Bgt_Un, Code.Ble_Un_S => OpCodes.Ble_Un,
            Code.Blt_Un_S => OpCodes.Blt_Un, Code.Leave_S => OpCodes.Leave, _ => o,
        };
    }
}
