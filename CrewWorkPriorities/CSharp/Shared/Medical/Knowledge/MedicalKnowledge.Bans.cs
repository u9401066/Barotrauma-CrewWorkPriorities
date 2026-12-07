using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The ban list (<see cref="ItemBans"/>, 2.20.5) in the medical knowledge: a banned item's treatments are never
    /// added, from any source (its own declaration, medical.xml, Neurotrauma, derived), so nothing offers, steps towards,
    /// stocks, makes or asks for it, and an affliction only it would treat is reported as such ("只有禁用的…") instead
    /// of as one nobody knows a treatment for. Vanilla's own lists still carry the item's declaration: first aid drops it
    /// there (<see cref="FirstAidRules"/>, via <see cref="ItemBans.Drop(Dictionary{Identifier, float})"/>).
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>Per affliction, the banned items that would have treated it (for the reports' wording).</summary>
        private static readonly Dictionary<Identifier, List<Identifier>> bannedFor = new Dictionary<Identifier, List<Identifier>>();

        /// <summary>A new build of the knowledge: the bans are noted again as the remedies are added.</summary>
        private static void ResetBans() => bannedFor.Clear();

        /// <summary>A banned item's remedy is kept out of the knowledge (and noted for the reports): true when it is.</summary>
        private static bool Banned(Condition c, Remedy remedy)
        {
            if (!ItemBans.Banned(remedy.Item)) { return false; }
            if (remedy.Effect <= 0f) { return true; }
            if (!bannedFor.TryGetValue(c.Prefab.Identifier, out var items)) { bannedFor[c.Prefab.Identifier] = items = new List<Identifier>(); }
            if (!items.Contains(remedy.Item)) { items.Add(remedy.Item); }
            return true;
        }

        /// <summary>
        /// When nothing allowed treats an affliction: "只有禁用的 X" if banned items would (the medic has nothing to give
        /// and says why), else null.
        /// </summary>
        private static string BannedNote(Condition c) =>
            bannedFor.TryGetValue(c.Prefab.Identifier, out var items) && items.Count > 0
                ? $"只有禁用的{string.Join("、", items.Take(2).Select(ShortName))}能治"
                : null;

        /// <summary>A &lt;Ban&gt; row in medical.xml: read by ItemBans; here only checked, so a broken row is reported with the others.</summary>
        private static void BanElement(System.Xml.Linq.XElement e, string mods) => ItemBans.Parse(e, mods, tableWarnings);
    }
}
