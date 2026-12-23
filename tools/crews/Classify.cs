using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpCrews
{
    internal enum Class { Crew, Entity, Shared, Helper }

    internal sealed class Verdict
    {
        public Field Field;
        public Class Class;
        public string Kind, Why;
        /// <summary>3 sure, 2 likely, 1 a guess: look at it by hand.</summary>
        public int Sure;
        /// <summary>A crew's field: "round" (new at every start) or "session"; a static field: "" (rounds.txt says which it will be).</summary>
        public string Life = "";
        /// <summary>A crew's state: it moves into a CrewState or SessionState.</summary>
        public bool Crews => Class is Class.Crew or Class.Entity;
    }

    /// <summary>
    /// The class of every static field: per crew, keyed by an entity, shared by design, helper. In doubt per crew: a crew's
    /// field left shared mixes two crews without a word, a shared one made per crew only costs memory and work.
    /// What the code can't show stands in crews.txt: "shared|crew|entity|helper Type[.field] | why".
    /// </summary>
    internal sealed class Classifier
    {
        private readonly Facts facts;
        private readonly Inside inside;
        private readonly Decisions decisions;
        private readonly List<(Class Class, string Pattern, string Why)> rules = new List<(Class, string, string)>();
        public readonly HashSet<string> Used = new HashSet<string>();

        public Classifier(Facts facts, string rulesFile, Decisions decisions)
        {
            this.facts = facts;
            this.decisions = decisions;
            inside = new Inside(facts);
            if (rulesFile == null || !File.Exists(rulesFile)) { return; }
            foreach (var raw in File.ReadAllLines(rulesFile))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') { continue; }
                var halves = line.Split('|', 2);
                var words = halves[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                foreach (var pattern in words.Skip(1)) { rules.Add((Enum.Parse<Class>(words[0], true), pattern, halves.Length > 1 ? halves[1].Trim() : "")); }
            }
        }

        public IEnumerable<string> Unused => rules.Select(r => r.Pattern).Where(p => !Used.Contains(p));

        public Verdict Of(Field f)
        {
            var v = Judge(f);
            // Only a guess that it is everyone's: the line that keeps it from round to round says whose it is.
            if (v.Class == Class.Shared && v.Sure == 1 && decisions.Session(f)) { v = Say(Class.Crew, "rule", 3, "rounds.txt keeps it for the session"); }
            v.Field = f;
            v.Life = f.State switch { "CrewState" => "round", "SessionState" => "session", _ => "" };
            return v;
        }

        private static IEnumerable<Reference> Real(Field f) => f.References.Where(r => !r.Dev);

        /// <summary>Made anew at the start of some method, whatever it held: nothing old lives on, so no reset is missing.</summary>
        private bool Recomputed(Field f) => Real(f).Any(r => !facts.InReset(r) && r.Method != null && ((r.Use & Use.Clear) != 0 || r.Use == Use.Write) &&
            !r.Node.Ancestors().TakeWhile(a => a is not BaseMethodDeclarationSyntax).Any(a => a is IfStatementSyntax or ForEachStatementSyntax or ForStatementSyntax or WhileStatementSyntax or LambdaExpressionSyntax or SwitchSectionSyntax or ConditionalExpressionSyntax));

        private static Verdict Say(Class c, string kind, int sure, string why) => new Verdict { Class = c, Kind = kind, Sure = sure, Why = why };

        private Verdict Judge(Field f)
        {
            // What a person decided comes first, the most exact pattern winning.
            string full = f.Key, type = f.Holder.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
            foreach (var r in rules.OrderByDescending(r => r.Pattern.Length))
            {
                if (r.Pattern == full || r.Pattern == type || r.Pattern == f.Outer.Name || ((r.Pattern.EndsWith("/") || r.Pattern.EndsWith(".cs")) && f.File.StartsWith(r.Pattern)))
                {
                    // A rule about a whole class doesn't turn its constants into state.
                    if (r.Pattern != full && Constant(f) is Verdict constant) { return constant; }
                    Used.Add(r.Pattern);
                    return Say(r.Class, "rule", 3, $"crews.txt {r.Pattern}: {r.Why}");
                }
            }
            if (AskedAnew(f)) { return Say(Class.Crew, "state", 3, "worked out anew at every round's start"); }
            if (AsksClock(f)) { return Say(Class.Crew, "state", 2, "its first value asks the clock: static, it is the time of the class's first use, whatever round it is"); }
            // "TestOff": play only reads it.
            if (f.State == "CrewState" && f.References.Any(r => r.Dev && (r.Use & (Use.Write | Use.Mutate)) != 0)) { return Say(Class.Crew, "state", 3, "the test harness sets it, for a round"); }
            if (Constant(f) is Verdict c) { return c; }

            var t = f.Type;
            var outside = Real(f).Where(r => !facts.InReset(r)).ToList();
            var writes = Real(f).Where(r => (r.Use & Use.Write) != 0).ToList();
            var changes = Real(f).Where(r => (r.Use & (Use.Write | Use.Mutate)) != 0).ToList();
            // A CrewState is new each round: no reset has to say so.
            bool reset = f.State == "CrewState" || Real(f).Any(r => facts.InReset(r) && (r.Use & (Use.Write | Use.Mutate)) != 0);

            if (t.TypeKind == TypeKind.Delegate || f.Symbol.AssociatedSymbol is IEventSymbol)
            {
                bool wired = writes.All(r => r.Method == null || facts.Wires.Contains(r.Method));
                return Say(Class.Shared, "wiring", wired ? 3 : 2, wired ? "a delegate set in Wiring" : "a delegate set outside Wiring");
            }
            if (f.Symbol.GetAttributes().Any(a => a.AttributeClass?.Name == "ThreadStaticAttribute")) { return Say(Class.Shared, "engine", 3, "per thread"); }
            // Settings: only the settings' reader writes them.
            bool settingsType = f.Holder.Name is "Settings" or "Fixes" or "Weights";
            if (writes.Count > 0 || settingsType)
            {
                var foreign = changes.Where(r => r.Method != null && !facts.Loads.Contains(r.Method) && !facts.Wires.Contains(r.Method)).ToList();
                bool loaded = changes.Any(r => r.Method != null && facts.Loads.Contains(r.Method));
                if (foreign.Count == 0 && (loaded || settingsType)) { return Say(Class.Shared, "setting", loaded ? 3 : 2, "only the settings' reader writes it"); }
                if (settingsType && foreign.All(r => r.Method.ContainingType.Name is "Settings" or "Fixes" || r.Method.Name.Contains("Default"))) { return Say(Class.Shared, "setting", 2, "in the settings class"); }
            }
            if (changes.Count > 0 && !f.Once && changes.All(r => r.Method != null && facts.Loads.Contains(r.Method))) { return Say(Class.Shared, "setting", 3, "written by the settings' reader"); }
            // By the name of the method that writes it: no evidence against a field that has been a crew's.
            if (f.State != "CrewState" && changes.Count > 0 && changes.All(r => r.Method == null || facts.Wires.Contains(r.Method)) && !Contents(t).Any(inside.Changing) && inside.Changed(f, within: true) == null) { return Say(Class.Shared, "wiring", 2, "filled once at start-up"); }

            switch (f.Area)
            {
                case "Dev": return Say(Class.Shared, "engine", 2, "the test harness");
                case "Domain": return Say(Class.Helper, "constant", 3, "Domain keeps no state (lint R13)");
                case "Foundation" when f.File.Contains("/Items/"): return Say(Class.Shared, "catalogue", 3, "what items are good for (prefabs, the same for everyone)");
                case "Foundation" when changes.Count > 0 && Aboard(t) is ITypeSymbol aboard: return Say(Class.Crew, "state", 1, $"in the engine, but it holds a {aboard.Name}");
                case "Foundation": return Say(Class.Shared, "engine", 2, "the engine: settings, log, measuring, compatibility");
            }

            if (Scratch(f, outside) is string buffer) { return Say(Class.Helper, "scratch", f.Symbol.DeclaredAccessibility == Accessibility.Private ? 3 : 2, buffer); }

            if (changes.Count == 0 && Facts.IsCollection(t) && Contents(t).Any(inside.Changing)) { return Say(Class.Crew, "state", 1, $"what stands in it is a {Contents(t).First(inside.Changing).Name}, which changes"); }
            if (changes.Count == 0 && inside.Changed(f) is Microsoft.CodeAnalysis.SyntaxNode there) { return Say(Class.Crew, "state", 1, $"nothing sets it, but what stands in it is changed (or can't be followed) at {facts.Source.At(there)}"); }

            if (Facts.IsTable(t))
            {
                var keys = KeyParts(((INamedTypeSymbol)t).TypeArguments[0]).ToList();
                string entity = keys.Select(EntityKind).FirstOrDefault(k => k != null);
                bool whole = outside.Any(r => (r.Use & Use.Whole) != 0), escapes = outside.Any(r => (r.Use & Use.Escape) != 0);
                if (entity != null)
                {
                    if (whole) { return Say(Class.Crew, "keyed-whole", 3, $"keyed by {entity}, but gone through or counted: {Where(outside, Use.Whole)}"); }
                    if (outside.Any(r => (r.Use & Use.Clear) != 0 && !Capped(r))) { return Say(Class.Crew, "keyed-whole", 3, $"keyed by {entity}, but emptied while playing: {Where(outside, Use.Clear)}"); }
                    if (escapes) { return Say(Class.Crew, "keyed-escapes", 1, $"keyed by {entity}, handed on whole: {Where(outside, Use.Escape)}"); }
                    if (entity is "a person" or "an objective") { return Say(Class.Entity, "keyed-person", 3, $"asked only by {entity}"); }
                    return Say(Class.Entity, "keyed-thing", 2, $"asked only by {entity}: two crews at the same {entity.Split(' ').Last()} would share the entry");
                }
                // A fact about a prefab is the same for everyone; a set ("said already"), a time or somebody beside it is not such a fact.
                var given = ((INamedTypeSymbol)t).TypeArguments.Skip(1).ToList();
                bool prefabs = keys.All(k => k.Name.EndsWith("Prefab") || k.Name == "Type");
                if (prefabs && !reset && (given.Count == 0 || given.Any(g => g.SpecialType == SpecialType.System_Double || Aboard(g) != null || inside.Changing(g)))) { return Say(Class.Crew, "state", 2, "by prefab, but no fact about the prefab"); }
                if (prefabs && !reset) { return Say(Class.Shared, "cache", 3, "by prefab, kept between rounds"); }
                if (prefabs) { return Say(Class.Crew, "state", 2, "by prefab, but forgotten each round"); }
                if (!reset && outside.Any(r => (r.Use & Use.Clear) != 0 && r.Method != null && !facts.Loads.Contains(r.Method))) { return Say(Class.Crew, "state", 2, "emptied while playing: true for a while only"); }
                if (!reset && !whole) { return Say(Class.Shared, "cache", 1, "by a name or number, never forgotten: a cache?"); }
                return Say(Class.Crew, "state", reset ? 3 : 2, reset ? "forgotten each round" : "changes while playing");
            }

            if (t.Name is "MethodInfo" or "FieldInfo" or "PropertyInfo" or "Type" or "Assembly" or "ConstructorInfo") { return Say(Class.Shared, "cache", 3, "reflection on code that is loaded once"); }
            // An object of the mod's own that can change itself (a state machine's runs, a job cache, a claim book): state, however
            // its field looks and though nothing sets the field.
            if (facts.Source.Ours(t) && t.TypeKind == TypeKind.Class && inside.Changing(t)) { return Say(Class.Crew, "state", 2, reset ? "forgotten each round" : $"holds a {t.Name}, which changes"); }
            // Handed on before anything is in it: what it is handed to fills it.
            if (changes.Count == 0 && Facts.IsCollection(t) && !Filled(f.Initializer) && outside.Any(r => (r.Use & Use.Escape) != 0)) { return Say(Class.Crew, "state", 1, $"handed on empty, filled there: {Where(outside, Use.Escape)}"); }
            if (changes.Count == 0) { return Say(Class.Helper, "constant", 2, "nothing changes it"); }
            // "if (x == null) { x = …; }" is a cache only of what is there for everyone and all the time. The first bot found, or the
            // plan made once, looks the same: it would be the last round's in the next one, and the first crew's for the second.
            if (!reset && writes.Count > 0 && writes.All(r => Lazy(r)) && !changes.Any(r => (r.Use & Use.Write) == 0 && !Lazy(r)) && Timeless(t)) { return Say(Class.Shared, "cache", 2, "made once, on the first use"); }
            if (reset) { return Say(Class.Crew, "state", 3, "forgotten each round"); }
            return Recomputed(f) ? Say(Class.Crew, "state", 3, "made anew while playing") : Say(Class.Crew, "state", 2, "changes while playing, no reset found");
        }

        /// <summary>A CrewState's first value that asks something ("GameClock.Now"): another one each round, though nothing else may ever set it.</summary>
        private bool AskedAnew(Field f) => f.State == "CrewState" && f.Initializer != null && f.Initializer.DescendantNodesAndSelf(n => n is not AnonymousFunctionExpressionSyntax)
            .Any(n => n is InvocationExpressionSyntax || n is SimpleNameSyntax && facts.Source.Model(n.SyntaxTree).GetSymbolInfo(n).Symbol is IPropertySymbol);

        /// <summary>A static field "= GameClock.Now + 30.0": meant for the start of a round, and worked out once. (The engine's own aside, which convert leaves too.)</summary>
        private bool AsksClock(Field f) => f.State.Length == 0 && f.Initializer != null && f.Area is not ("Dev" or "Domain" or "Foundation") && f.Initializer.DescendantNodesAndSelf(n => n is not AnonymousFunctionExpressionSyntax).OfType<SimpleNameSyntax>()
            .Any(n => n.Parent is MemberAccessExpressionSyntax m && m.Name == n && facts.Source.Model(n.SyntaxTree).GetSymbolInfo(n).Symbol?.ContainingType?.Name == "GameClock");

        /// <summary>Never changes after it is made.</summary>
        private Verdict Constant(Field f)
        {
            var t = f.Type;
            if (Contents(t).Prepend(t).Any(x => x.Name == "Slot" && x.ContainingType?.Name == "Perf")) { return Say(Class.Helper, "perf", 3, "a clock for cwp_perf"); }
            if (!f.Once) { return null; }
            if (t.ContainingType?.Name == "Fixes" || f.Holder.Name == "Fixes") { return Say(Class.Shared, "setting", 3, "a switch or number of the settings"); }
            if (t.IsValueType || t.SpecialType == SpecialType.System_String || t.Name is "Identifier" or "Regex" or "FieldInfo" or "MethodInfo" or "PropertyInfo" or "ConstructorInfo" or "Type" or "Random")
            {
                return Real(f).Any(r => (r.Use & Use.Mutate) != 0) || inside.Changed(f) != null ? null : Say(Class.Helper, "constant", 3, "readonly value");
            }
            if (t.TypeKind == TypeKind.Delegate) { return Say(Class.Helper, "constant", 3, "a readonly delegate"); }
            bool filled = Filled(f.Initializer);
            bool changed = Real(f).Any(r => (r.Use & Use.Mutate) != 0 && r.Method != null && r.Method.MethodKind != MethodKind.StaticConstructor);
            if (Facts.IsCollection(t))
            {
                if (changed) { return null; }
                // The table never changes, but what stands in it does (the audit's monitors, each with its own counts).
                if (filled && (Contents(t).Any(inside.Changing) || inside.Changed(f) != null)) { return null; }
                if (filled) { return Say(Class.Helper, "constant", 3, "a table filled where it is declared, nothing changes it"); }
                // Empty at first, not changed by name: changed through an alias, or a dead field.
                return Real(f).Any(r => (r.Use & Use.Escape) != 0) ? null : Say(Class.Helper, "constant", 2, "nothing changes it");
            }
            // An object of the mod's own (a spec, a rule set): state only if its class can change.
            if (!changed && t is INamedTypeSymbol own && !inside.Changing(own) && inside.Frozen(own)) { return Say(Class.Helper, "constant", 3, "a readonly object that can't change"); }
            if (!facts.Source.Ours(t) && !changed) { return Say(Class.Helper, "constant", 2, "a readonly object of the game or .NET"); }
            return null;
        }

        private static IEnumerable<ITypeSymbol> Contents(ITypeSymbol t) => t is IArrayTypeSymbol array ? new[] { array.ElementType } : t is INamedTypeSymbol n ? n.TypeArguments : Enumerable.Empty<ITypeSymbol>();

        /// <summary>What a type names that belongs to a round and somebody in it: a person, a thing, a room, a sub, a level; null: nothing of the kind.</summary>
        private static ITypeSymbol Aboard(ITypeSymbol t, int depth = 0) => t == null || depth > 4 || t.TypeKind == TypeKind.Delegate ? null :
            EntityKind(t) != null || t.Name is "Level" or "GameSession" or "Mission" or "Order" or "CharacterHealth" or "WayPoint" || t.BaseType?.Name == "Mission" ? t :
            (t is INamedTypeSymbol { IsTupleType: true } tuple ? tuple.TupleElements.Select(e => e.Type) : Contents(t)).Select(p => Aboard(p, depth + 1)).FirstOrDefault(a => a != null);

        /// <summary>There for everyone and all the time: a prefab, a name, a piece of code; lists and tables of those.</summary>
        private static bool Timeless(ITypeSymbol t) => t.SpecialType == SpecialType.System_String || t.Name is "Identifier" or "Regex" or "Type" or "Assembly" or "MethodInfo" or "FieldInfo" or "PropertyInfo" or "ConstructorInfo" or "XElement" ||
            t.Name.EndsWith("Prefab") || Facts.IsCollection(t) && Contents(t).Any() && Contents(t).All(Timeless);

        /// <summary>if (x.Count > 200) { x.Clear(); }.</summary>
        private static bool Capped(Reference r) => r.Node.Ancestors().OfType<IfStatementSyntax>().FirstOrDefault()?.Condition.ToString().Contains(".Count >") ?? false;

        private static bool Filled(ExpressionSyntax e) => e switch
        {
            null => false,
            BaseObjectCreationExpressionSyntax o => o.Initializer?.Expressions.Count > 0 || (o.ArgumentList?.Arguments.Any(a => !(a.Expression is LiteralExpressionSyntax || a.Expression.ToString().Contains("Comparer") || a.Expression is ObjectCreationExpressionSyntax)) ?? false),
            ArrayCreationExpressionSyntax a => a.Initializer != null,
            ImplicitArrayCreationExpressionSyntax or InitializerExpressionSyntax => true,
            _ => true,
        };

        /// <summary>A buffer kept only so no list is made anew: every method that uses it empties it first.</summary>
        private string Scratch(Field f, List<Reference> outside)
        {
            if (!f.Once || !Facts.IsCollection(f.Type) || f.Type is IArrayTypeSymbol || outside.Count == 0) { return null; }
            var byMethod = outside.GroupBy(r => r.Method, SymbolEqualityComparer.Default).ToList();
            if (byMethod.Any(g => g.Key == null)) { return null; }
            foreach (var g in byMethod)
            {
                var first = g.OrderBy(r => r.Node.SpanStart).First();
                if ((first.Use & Use.Clear) == 0) { return null; }
                // Emptied on some path only (a refresh that returns early keeps last second's entries): state.
                if (first.Node.Ancestors().TakeWhile(a => a is not BaseMethodDeclarationSyntax).Any(a => a is IfStatementSyntax or ForEachStatementSyntax or ForStatementSyntax or WhileStatementSyntax or LambdaExpressionSyntax or SwitchSectionSyntax)) { return null; }
            }
            return byMethod.Count == 1 ? $"only {byMethod[0].Key.Name} uses it and empties it first" : $"each of its {byMethod.Count} methods empties it first";
        }

        private static bool Lazy(Reference r)
        {
            if (r.Method == null) { return true; }
            var a = r.Node.Ancestors().OfType<AssignmentExpressionSyntax>().FirstOrDefault();
            if (a != null && a.OperatorToken.ValueText == "??=") { return true; }
            string name = ((SimpleNameSyntax)r.Node).Identifier.ValueText;
            return r.Node.Ancestors().OfType<IfStatementSyntax>().Any(i => i.Condition.ToString().Contains(name + " == null") || i.Condition.ToString().Contains(name + " is null"));
        }

        private static string Where(List<Reference> list, Use use)
        {
            var r = list.First(x => (x.Use & use) != 0);
            return $"{r.Method?.Name ?? "?"}:{r.Node.SyntaxTree.GetLineSpan(r.Node.Span).StartLinePosition.Line + 1}";
        }

        private static IEnumerable<ITypeSymbol> KeyParts(ITypeSymbol key) =>
            key is INamedTypeSymbol { IsTupleType: true } tuple ? tuple.TupleElements.SelectMany(e => KeyParts(e.Type)) : new[] { key };

        public static string EntityKind(ITypeSymbol type)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                switch (t.Name)
                {
                    case "Character" or "Limb" or "AIController" or "AIObjectiveManager" or "CharacterInfo" or "Client": return "a person";
                    case "AIObjective": return "an objective";
                    case "Item": return "an item";
                    case "Hull": return "a room";
                    case "Gap": return "a gap";
                    case "Submarine": return "a sub";
                    case "ItemComponent": return "a device";
                    case "Entity" or "MapEntity" or "Inventory": return "a thing";
                }
            }
            return null;
        }
    }
}
