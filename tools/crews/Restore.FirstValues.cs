using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>The first values, moved back from a state's constructor into the static constructor of the class they came from.</summary>
    internal static partial class Restore
    {
        /// <summary>The class of the lambdas in moved first values, under the class the fields came from.</summary>
        internal const string Lambdas = "<>c__first";

        /// <summary>The first values' lambdas stay when the state goes, as those of the class itself.</summary>
        private static void Keep(TypeDefinition state, TypeDefinition owner)
        {
            foreach (var inner in state.NestedTypes.ToList())
            {
                state.NestedTypes.Remove(inner);
                inner.Name = inner.Name == "<>c" ? Lambdas + state.Name : inner.Name + (state.Name == "CrewState" ? "_901" : "_902");
                foreach (var made in inner.Methods.Where(m => m.Name.StartsWith("<.ctor>"))) { made.Name = "<.cctor>" + made.Name.Substring("<.ctor>".Length); }
                owner.NestedTypes.Add(inner);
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
            // A static constructor runs once, so the compiler keeps no delegate there; elsewhere it does ("ldsfld kept; dup; brtrue L; pop;
            // …; dup; stsfld kept; L:"). Only the making stays.
            foreach (var kept in first.Where(i => i.OpCode == OpCodes.Ldsfld && i.Operand is FieldReference f && f.DeclaringType.Name[0] == '<' && i.Next.OpCode == OpCodes.Dup && i.Next.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S && i.Next.Next.Next.OpCode == OpCodes.Pop).ToList())
            {
                var store = first.FirstOrDefault(i => i.OpCode == OpCodes.Stsfld && i.Operand == kept.Operand);
                if (store == null || store.Next != (Instruction)kept.Next.Next.Operand || store.Previous.OpCode != OpCodes.Dup) { continue; }
                foreach (var gone in new[] { kept, kept.Next, kept.Next.Next, kept.Next.Next.Next, store.Previous, store }) { first.Remove(gone); Remove(from.GetILProcessor(), from, gone); }
            }
            foreach (var i in first)
            {
                if (i.OpCode == OpCodes.Stfld && i.Operand is FieldReference f && direct.TryGetValue(f.DeclaringType.FullName + "::" + f.Name, out var field)) { Become(i, OpCodes.Stsfld, field); }
            }
            foreach (var v in from.Variables) { to.Body.Variables.Add(v); }
            int at = 0;
            foreach (var i in first) { from.Instructions.Remove(i); to.Body.Instructions.Insert(at++, i); }
        }
    }
}
