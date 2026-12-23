using Microsoft.CodeAnalysis;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>The CrewState and SessionState classes convert has made, with their places in Crews.Now.</summary>
    internal static class Slots
    {
        internal sealed class Kept { public INamedTypeSymbol Type; public string Name, At; public int Slot; }

        public static List<Kept> Read(Source source) => source.Types().Where(t => Facts.StateName(t) != null).Select(t => new Kept
        {
            Type = t,
            Name = Source.Chain(t),
            At = source.At(t.DeclaringSyntaxReferences[0].GetSyntax()),
            Slot = t.GetMembers("Slot").OfType<IFieldSymbol>().FirstOrDefault(f => f.IsConst)?.ConstantValue as int? ?? -1,
        }).OrderBy(s => s.Slot).ThenBy(s => s.Name, System.StringComparer.Ordinal).ToList();
    }
}
