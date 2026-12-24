using Barotrauma;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Damage modifiers whose affliction identifiers and types sit in each other's attribute. Vanilla's MatchesAffliction
    /// is "identifier in the identifiers, or type in the types", so afflictiontypes="acidburn" (an identifier) protects
    /// against nothing; the constructor only warns "Could not find any afflictions of the type". The constructor runs for
    /// every worn item and every limb as they are made, so a modifier that is right costs one hash lookup per entry.
    /// </summary>
    internal static partial class ContentFixes
    {
        /// <summary>Every affliction prefab's identifier and (non-empty) type, and how many prefabs there were when built.</summary>
        internal sealed class AfflictionKeys
        {
            /// <summary>Every affliction type some prefab has.</summary>
            public readonly HashSet<Identifier> Types = new HashSet<Identifier>();
            /// <summary>Every affliction identifier.</summary>
            public readonly HashSet<Identifier> Ids = new HashSet<Identifier>();
            /// <summary>The collection's size when built: a different size means content was added or removed.</summary>
            public int Count;
        }

        /// <summary>What <see cref="SortKeys"/> decided: the two new lists, and what moved which way.</summary>
        internal sealed class KeySort
        {
            /// <summary>The new afflictiontypes, in their old order, the moved ones last.</summary>
            public readonly List<Identifier> Types = new List<Identifier>();
            /// <summary>The new afflictionidentifiers, in their old order, the moved ones last.</summary>
            public readonly List<Identifier> Ids = new List<Identifier>();
            /// <summary>Identifiers that were written as types.</summary>
            public readonly List<Identifier> ToIds = new List<Identifier>();
            /// <summary>Types that were written as identifiers.</summary>
            public readonly List<Identifier> ToTypes = new List<Identifier>();
        }

        /// <summary>Built on first use; dropped by <see cref="Reset"/>; rebuilt on a miss when the collection's size changed.</summary>
        private static AfflictionKeys afflictionKeys;

        /// <summary>
        /// The lookup sets. Without <paramref name="check"/> the cached ones as they are (the cheap path); with it, built
        /// again if the affliction collection changed size since. Null while no affliction is loaded.
        /// </summary>
        private static AfflictionKeys Keys(bool check)
        {
            var keys = afflictionKeys;
            if (keys != null && !check) { return keys; }
            int count = AfflictionPrefab.Prefabs.prefabs.Count;
            if (keys != null && keys.Count == count) { return keys; }
            if (count == 0) { return null; }
            keys = new AfflictionKeys { Count = count };
            foreach (var prefab in AfflictionPrefab.Prefabs)
            {
                keys.Ids.Add(prefab.Identifier);
                if (!prefab.AfflictionType.IsEmpty) { keys.Types.Add(prefab.AfflictionType); }
            }
            afflictionKeys = keys;
            return keys;
        }

        /// <summary>Some entry isn't what its attribute says (or is nothing at all): only then is the rule worked out.</summary>
        private static bool Misses(DamageModifier modifier, AfflictionKeys keys)
        {
            if (!modifier.parsedAfflictionTypes.IsDefault)
            {
                foreach (var type in modifier.parsedAfflictionTypes) { if (!keys.Types.Contains(type)) { return true; } }
            }
            if (!modifier.parsedAfflictionIdentifiers.IsDefault)
            {
                foreach (var id in modifier.parsedAfflictionIdentifiers) { if (!keys.Ids.Contains(id)) { return true; } }
            }
            return false;
        }

        /// <summary>
        /// The move rule (pure). An entry of <paramref name="types"/> that is no affliction type but is an affliction
        /// identifier moves to the identifiers; an entry of <paramref name="ids"/> that is no identifier but is a type
        /// moves to the types. An entry valid where it is (even if it is valid in both, like "burn" or "stun") and an
        /// entry that is neither stay. Duplicates are written once. Identifiers compare ignoring case, like vanilla's.
        /// The identifiers are never emptied by a move: an entry moved out of them when it was the last one stays there as
        /// well (it matches no identifier), since vanilla reads an empty list as "every affliction" on its own
        /// (DamageModifier.MatchesAfflictionIdentifier: a species with damage="0" on every limb would count as immune to
        /// fire and never flee a burning room). Null when nothing moves (that kept entry included), so a right definition
        /// is never rewritten. Checked by cwp:selftest.
        /// </summary>
        internal static KeySort SortKeys(IEnumerable<Identifier> types, IEnumerable<Identifier> ids, ISet<Identifier> knownTypes, ISet<Identifier> knownIds)
        {
            bool WrongType(Identifier t) => !knownTypes.Contains(t) && knownIds.Contains(t);
            bool WrongId(Identifier i) => !knownIds.Contains(i) && knownTypes.Contains(i);
            var typeList = types?.ToList() ?? new List<Identifier>();
            var idList = ids?.ToList() ?? new List<Identifier>();
            if (!typeList.Any(WrongType) && !idList.Any(WrongId)) { return null; }
            var sort = new KeySort();
            void AddOnce(List<Identifier> list, Identifier value)
            {
                if (!list.Contains(value)) { list.Add(value); }
            }
            foreach (var t in typeList) { AddOnce(WrongType(t) ? sort.ToIds : sort.Types, t); }
            foreach (var i in idList) { AddOnce(WrongId(i) ? sort.ToTypes : sort.Ids, i); }
            foreach (var t in sort.ToIds) { AddOnce(sort.Ids, t); }
            foreach (var i in sort.ToTypes) { AddOnce(sort.Types, i); }
            if (sort.Ids.Count == 0 && idList.Count > 0) { foreach (var i in sort.ToTypes) { AddOnce(sort.Ids, i); } }
            if (sort.Types.SequenceEqual(typeList.Distinct()) && sort.Ids.SequenceEqual(idList.Distinct())) { return null; }
            return sort;
        }

        /// <summary>
        /// Writes the decision through the AfflictionTypes / AfflictionIdentifiers setters, which keep the raw strings
        /// (MatchesAfflictionType and other mods read those) and the parsed arrays in step.
        /// </summary>
        internal static void Rewrite(DamageModifier modifier, KeySort sort)
        {
            modifier.AfflictionTypes = string.Join(",", sort.Types.Select(t => t.Value));
            modifier.AfflictionIdentifiers = string.Join(",", sort.Ids.Select(i => i.Value));
        }

        /// <summary>A parsed list, empty when it was never set.</summary>
        private static IEnumerable<Identifier> Entries(ImmutableArray<Identifier> parsed) => parsed.IsDefault ? Enumerable.Empty<Identifier>() : parsed;

        /// <summary>Repairs one modifier in place and says what moved; false when nothing was wrong.</summary>
        internal static bool Repair(DamageModifier modifier, ContentPackage package, string debugName)
        {
            var keys = Keys(false);
            if (keys == null || !Misses(modifier, keys)) { return false; }
            // A miss: maybe content changed since the sets were built.
            var fresh = Keys(true);
            if (fresh == null || (fresh != keys && !Misses(modifier, fresh))) { return false; }
            keys = fresh;
            var sort = SortKeys(Entries(modifier.parsedAfflictionTypes), Entries(modifier.parsedAfflictionIdentifiers), keys.Types, keys.Ids);
            // Never "both empty": that would match every affliction. A moved entry is never empty, so this can't happen.
            if (sort == null || sort.Types.Count + sort.Ids.Count == 0) { return false; }
            Rewrite(modifier, sort);
            SaySorted(sort, package, debugName);
            return true;
        }

        /// <summary>What moved, once per item (a limb's: per package) and entry.</summary>
        private static void SaySorted(KeySort sort, ContentPackage package, string debugName)
        {
            string pack = PackageName(package);
            string owner = OwnerName(debugName, out bool wearable);
            // A limb's debug name is its character's (a person's name for humans): one line per package and entry.
            string who = wearable ? $"「{owner}」" : $"角色「{owner}」的身體";
            string keyOwner = wearable ? owner : "body";
            foreach (var id in sort.ToIds)
            {
                Say($"{pack}|{keyOwner}|toid|{id.Value.ToLowerInvariant()}",
                    $"{pack} 的{who}：防護寫在類型欄的 {id.Value} 其實是病症名稱 → 已改成依名稱比對（原本這項防護沒有作用）");
            }
            foreach (var type in sort.ToTypes)
            {
                Say($"{pack}|{keyOwner}|totype|{type.Value.ToLowerInvariant()}",
                    $"{pack} 的{who}：防護寫在名稱欄的 {type.Value} 其實是病症類型 → 已改成依類型比對（原本這項防護沒有作用）");
            }
        }

        /// <summary>Postfix on DamageModifier's constructor (wearables, limbs, ragdolls, a client's prefab tooltips).</summary>
        private static void ModifierPostfix(DamageModifier __instance, ContentXElement element, string parentDebugName)
        {
            if (!Settings.Wearables || PlayMode.LeftAlone) { return; }
            try { Repair(__instance, element?.ContentPackage, parentDebugName); }
            catch (Exception e) { ModLog.Error("相容修正（防護）", e); }
        }
    }
}
