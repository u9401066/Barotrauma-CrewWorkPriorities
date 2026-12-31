// 2.22.6 K2 (SPEC-2.22.6 §3.9 P2): the memo's key, its kept entries and its scratch. Everything here is reused: an answer's
// arrays grow to the longest list seen and stay. The afflictions' fingerprint is MedStock.Fingerprint's (count, strengths
// rounded to 5, buffs and anything under 1 left out), read through ICollection.CopyTo into a reused array: vanilla's
// GetAllAfflictions() is its dictionary's key collection (v1.15.40.0 CharacterHealth.cs:315; Ref R70), whose enumerator
// would be boxed through the interface.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The memo's key, kept entries and scratch (2.22.6).</summary>
    internal static partial class MemoSuitable
    {
        /// <summary>What a kept answer was computed for, besides vanilla's own answer (<see cref="Entries"/>).</summary>
        private struct Key
        {
            /// <summary>Who asked (null: a look without a user).</summary>
            public Character User;
            /// <summary>Whose health was asked about.</summary>
            public CharacterHealth Health;
            /// <summary>The limb asked about (null: the whole body).</summary>
            public Limb Limb;
            /// <summary>ignoreHidden, the two thresholds, inside a CWP look-up, the user is a managed bot (bits 0-4).</summary>
            public int Flags;
            /// <summary>predictFutureDuration.</summary>
            public float Predict;
            /// <summary>The patient's afflictions in one number.</summary>
            public long Print;
            /// <summary>The settings revision (bans, derived items, every switch the rules read).</summary>
            public int Settings;
            /// <summary>The item catalog's revision.</summary>
            public int Catalog;
            /// <summary>The patient's vitality (the oxygen rules read it).</summary>
            public float Vitality;
            /// <summary>The patient's oxygen (the oxygen rules read it).</summary>
            public float Oxygen;
            /// <summary>2.22.8 memokey: the item scan's version (the stock and reserve the rules read); 0 with the switch off.</summary>
            public int Stock;
            /// <summary>2.22.8 memokey: the rescuer's pockets (<see cref="PocketStamp"/>); 0 with the switch off.</summary>
            public long Pockets;

            /// <summary>Every field the same (references by identity, numbers bit for bit).</summary>
            public bool Equals(in Key o) =>
                ReferenceEquals(User, o.User) && ReferenceEquals(Health, o.Health) && ReferenceEquals(Limb, o.Limb) && Flags == o.Flags &&
                Bits(Predict) == Bits(o.Predict) && Print == o.Print && Settings == o.Settings && Catalog == o.Catalog &&
                Bits(Vitality) == Bits(o.Vitality) && Bits(Oxygen) == Bits(o.Oxygen) && Stock == o.Stock && Pockets == o.Pockets;
        }

        /// <summary>A dictionary's entries in its enumeration order (reused arrays).</summary>
        private sealed class Entries
        {
            /// <summary>The item identifiers.</summary>
            private Identifier[] ids = new Identifier[16];
            /// <summary>Their suitabilities.</summary>
            private float[] values = new float[16];
            /// <summary>How many are in use.</summary>
            public int Count { get; private set; }

            /// <summary>Takes the dictionary's entries in its order.</summary>
            public void Fill(Dictionary<Identifier, float> from)
            {
                Grow(from.Count);
                int n = 0;
                foreach (var pair in from) { ids[n] = pair.Key; values[n] = pair.Value; n++; }
                Count = n;
            }

            /// <summary>Takes another's entries.</summary>
            public void CopyFrom(Entries other)
            {
                Grow(other.Count);
                Array.Copy(other.ids, ids, other.Count);
                Array.Copy(other.values, values, other.Count);
                Count = other.Count;
            }

            /// <summary>Puts the entries into the dictionary, emptied first: a dictionary filled after Clear enumerates in insertion order, as the fresh answer did.</summary>
            public void WriteTo(Dictionary<Identifier, float> into)
            {
                into.Clear();
                for (int i = 0; i < Count; i++) { into[ids[i]] = values[i]; }
            }

            /// <summary>The same entries in the same order.</summary>
            public bool SameAs(Entries other)
            {
                if (other.Count != Count) { return false; }
                for (int i = 0; i < Count; i++)
                {
                    if (ids[i] != other.ids[i] || Bits(values[i]) != Bits(other.values[i])) { return false; }
                }
                return true;
            }

            /// <summary>The dictionary holds the same entries in the same order.</summary>
            public bool SameAs(Dictionary<Identifier, float> dict)
            {
                if (dict.Count != Count) { return false; }
                int i = 0;
                foreach (var pair in dict)
                {
                    if (ids[i] != pair.Key || Bits(values[i]) != Bits(pair.Value)) { return false; }
                    i++;
                }
                return true;
            }

            /// <summary>
            /// 2.22.8 memokey (8M-11): the items whose suitability differs between these entries and the dictionary (only on
            /// one side, or another value), at most <paramref name="max"/>, as "id 30→-1"; null when only the order differs.
            /// Called only for a mismatch (once a round), so it may allocate.
            /// </summary>
            public string Differ(Dictionary<Identifier, float> fresh, int max)
            {
                var parts = new List<string>();
                for (int i = 0; i < Count && parts.Count < max; i++)
                {
                    if (!fresh.TryGetValue(ids[i], out float now)) { parts.Add($"{ids[i]} {values[i]:0.##}→（沒有）"); }
                    else if (Bits(now) != Bits(values[i])) { parts.Add($"{ids[i]} {values[i]:0.##}→{now:0.##}"); }
                }
                foreach (var pair in fresh)
                {
                    if (parts.Count >= max) { break; }
                    bool kept = false;
                    for (int i = 0; i < Count && !kept; i++) { kept = ids[i] == pair.Key; }
                    if (!kept) { parts.Add($"{pair.Key}（沒有）→{pair.Value:0.##}"); }
                }
                return parts.Count == 0 ? null : string.Join("、", parts);
            }

            /// <summary>Mixed into a hash (order counts).</summary>
            public long Mix(long h)
            {
                for (int i = 0; i < Count; i++) { h = Step(Step(h, ids[i].GetHashCode()), Bits(values[i])); }
                return Step(h, Count);
            }

            /// <summary>Room for <paramref name="n"/> entries.</summary>
            private void Grow(int n)
            {
                if (ids.Length >= n) { return; }
                int size = Math.Max(n, ids.Length * 2);
                ids = new Identifier[size];
                values = new float[size];
            }
        }

        /// <summary>A kept answer.</summary>
        private sealed class Answer
        {
            /// <summary>What it was for.</summary>
            public Key Key;
            /// <summary>Vanilla's answer it started from.</summary>
            public readonly Entries Input = new Entries();
            /// <summary>The answer after CWP's rules.</summary>
            public readonly Entries Output = new Entries();
            /// <summary>The rules called <see cref="MedicalKnowledge.Asked"/>.</summary>
            public bool Asked;
        }

        /// <summary>One nesting depth's scratch.</summary>
        private sealed class Scratch
        {
            /// <summary>Vanilla's answer this call started from.</summary>
            public readonly Entries Input = new Entries();
            /// <summary>A sample's kept answer, to compare.</summary>
            public readonly Entries Expected = new Entries();
            /// <summary>A sample's kept Asked call.</summary>
            public bool ExpectedAsked;
        }

        /// <summary>Reused for the afflictions' fingerprint.</summary>
        private static Affliction[] afflictionBuffer = new Affliction[32];

        /// <summary>The key of this call (the afflictions' fingerprint read without allocation).</summary>
        private static Key KeyOf(CharacterHealth health, Character user, Limb limb, bool ignoreHidden, bool checkThreshold, bool checkSuggestion, float predictFuture)
        {
            var patient = health.Character;
            int flags = (ignoreHidden ? 1 : 0) | (checkThreshold ? 2 : 0) | (checkSuggestion ? 4 : 0) | (MedicalKnowledge.LookingUp ? 8 : 0) |
                (user != null && Config.IsManagedBot(user) ? 16 : 0);
            return new Key
            {
                User = user,
                Health = health,
                Limb = limb,
                Flags = flags,
                Predict = predictFuture,
                Print = Fingerprint(health),
                Settings = Config.Version,
                Catalog = ItemCatalog.Version,
                Vitality = patient?.Vitality ?? 0f,
                Oxygen = patient?.Oxygen ?? 0f,
                Stock = StockStamp(),
                Pockets = PocketStamp(user),
            };
        }

        /// <summary>
        /// The old key uses <see cref="MedStock.Fingerprint"/>'s five-point buckets. NT decisions also depend on
        /// sub-unit markers and buffs. With memokey on include exact strengths in the pass we already make.
        /// </summary>
        private static long Fingerprint(CharacterHealth health)
        {
            if (health.GetAllAfflictions() is not ICollection<Affliction> all) { return -1L; }
            int n = all.Count;
            if (afflictionBuffer.Length < n) { afflictionBuffer = new Affliction[Math.Max(n, afflictionBuffer.Length * 2)]; }
            all.CopyTo(afflictionBuffer, 0);
            bool exact = Fixes.CareMemoKey.On && Triage.VitalSignsAvailable;
            long count = 0, sum = 0;
            for (int i = 0; i < n; i++)
            {
                var a = afflictionBuffer[i];
                afflictionBuffer[i] = null;
                if (a?.Prefab == null) { continue; }
                if (exact)
                {
                    sum = Step(Step(sum, a.Prefab.Identifier.GetHashCode()), Bits(a.Strength));
                    continue;
                }
                if (a.Prefab.IsBuff || a.Strength < 1f) { continue; }
                count++;
                sum += (long)(a.Strength / 5f) * 31L + (a.Prefab.Identifier.GetHashCode() & 0x3FF);
            }
            return (count << 40) ^ sum;
        }

        /// <summary>The key and vanilla's answer in one hash.</summary>
        private static long Hash(in Key k, Entries input)
        {
            long h = unchecked((long)0xcbf29ce484222325UL);
            h = Step(h, k.User?.ID ?? -1);
            h = Step(h, k.Health?.GetHashCode() ?? 0);
            h = Step(h, k.Limb?.GetHashCode() ?? 0);
            h = Step(h, k.Flags);
            h = Step(h, Bits(k.Predict));
            h = Step(h, (int)k.Print);
            h = Step(h, (int)(k.Print >> 32));
            h = Step(h, k.Settings);
            h = Step(h, k.Catalog);
            h = Step(h, Bits(k.Vitality));
            h = Step(h, Bits(k.Oxygen));
            h = Step(h, k.Stock);
            h = Step(h, (int)k.Pockets);
            h = Step(h, (int)(k.Pockets >> 32));
            return input.Mix(h);
        }

        /// <summary>One mixing step (FNV-1a style on 32-bit words).</summary>
        private static long Step(long h, int v) => unchecked((h ^ (uint)v) * 0x100000001b3L);

        /// <summary>A float's bits (NaN equal to itself, 0 and -0 apart: exact).</summary>
        private static int Bits(float f) => BitConverter.SingleToInt32Bits(f);
    }
}
