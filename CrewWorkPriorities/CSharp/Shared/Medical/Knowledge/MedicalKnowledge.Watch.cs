using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// medical.xml &lt;Watch&gt; (2.20.5): the afflictions that heal by themselves while they are small, read here with the
    /// rest of the table and used by <see cref="Watch"/>; and what the treatment choice asks of it: which afflictions on
    /// a patient are being watched, whether an item would only treat watched ones there (then it isn't offered), and
    /// whether it would only treat what is known to heal by itself (the reserve of last doses keeps it then).
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        private static readonly Dictionary<Identifier, Watch.Row> watchRows = new Dictionary<Identifier, Watch.Row>();

        /// <summary>Something is on the watch list (without Neurotrauma nothing is: no cost at all).</summary>
        internal static bool HasWatchRows
        {
            get
            {
                Build();
                return watchRows.Count > 0;
            }
        }

        /// <summary>The &lt;Watch&gt; row for this affliction, or null (not listed: treated as before).</summary>
        internal static Watch.Row WatchRow(Identifier affliction)
        {
            Build();
            return watchRows.TryGetValue(affliction, out var row) ? row : null;
        }

        /// <summary>&lt;Watch affliction="…" below="…" turns="…" within="…" recheck="…" unless="…" why="…" /&gt;</summary>
        private static void WatchElement(XElement e)
        {
            float below = Number(e, "below", 0f);
            if (below <= 0f)
            {
                tableWarnings.Add($"medical.xml：<Watch> 要有大於 0 的 below（{e}）");
                return;
            }
            foreach (var id in Afflictions(e))
            {
                watchRows[id] = new Watch.Row
                {
                    Affliction = id,
                    Below = below,
                    Turns = Math.Max(Number(e, "turns", below), below),
                    Within = Number(e, "within", 60f),
                    Recheck = Number(e, "recheck", 0f),
                    Unless = (string)e.Attribute("unless") ?? "",
                    Why = (string)e.Attribute("why") ?? "",
                };
            }
        }

        /// <summary>One of the row's unless entries holds on the patient (forbids grammar: "bloodloss:20").</summary>
        internal static bool WatchUnless(Watch.Row row, CharacterHealth health) =>
            row.Unless.Length > 0 && health != null && row.Unless.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(p => ForbidHolds(p, id => Strength(health, id)));

        /// <summary>
        /// Vanilla's question counts it for an item now: at its treatment threshold, kept from vanilla bots (CWP adds its
        /// entries), or early by an entry's from. Below that it adds nothing to an item's score either way.
        /// </summary>
        private static bool Counted(Affliction a) =>
            !a.Prefab.IsBuff && a.Strength > 0f && (a.Strength >= a.Prefab.TreatmentThreshold || a.Prefab.TreatmentThreshold > a.Prefab.MaxStrength ||
                (Of(a.Identifier) is Condition k && Early(k, a)));

        /// <summary>The afflictions there that are being watched for this user (null: none, the usual case).</summary>
        private static HashSet<Affliction> WatchedOn(Character patient, List<Affliction> on, Character user)
        {
            if (!Watch.On || !HasWatchRows) { return null; }
            HashSet<Affliction> found = null;
            foreach (var a in on)
            {
                if (Watch.Watched(patient, a, user)) { (found ??= new HashSet<Affliction>()).Add(a); }
            }
            return found;
        }

        /// <summary>
        /// Everything there the item would treat is being watched (<see cref="Watch.EveryTargetWatched"/>): not offered
        /// there now. A step towards something else is added after this (AddSteps) and isn't affected.
        /// </summary>
        private static bool OnlyForWatched(Identifier item, List<Affliction> on, HashSet<Affliction> watched) =>
            watched != null && Watch.EveryTargetWatched(on.Where(a => Counted(a) && Treats(item, a)).Select(a => watched.Contains(a)));

        /// <summary>
        /// <see cref="NeedsCare(Character)"/> as this rescuer sees it: one under a player's first-aid order watches nothing
        /// (Watch), so a small wound the watch would leave counts for it (asked fresh, past the per-patient cache that
        /// leaves watched wounds out). The medic's own "對我下急救命令" line promises exactly that.
        /// </summary>
        public static bool NeedsCare(Character c, Character rescuer)
        {
            if (!Watch.Ordered(rescuer)) { return NeedsCare(c); }
            if (!Active || c?.CharacterHealth == null || c.IsDead) { return false; }
            return OnHold(c) == null && c.CharacterHealth.GetAllAfflictions().Any(a => NeedsCare(a, c.CharacterHealth, rescuer));
        }

        /// <summary>
        /// <see cref="NeedsCare(Character)"/> as of this instant (2.26.0): the kept answer may be from before the wound just dealt,
        /// and whoever says that nobody's life is at stake (Patients.IsUrgent) has to know that wound.
        /// </summary>
        internal static bool NeedsCareNow(Character c)
        {
            if (c != null && cared.TryGetValue(c, out var known) && known.At != GameClock.Now) { cared.Remove(c); }
            return NeedsCare(c);
        }

        /// <summary>
        /// For the reserve of last doses: everything there (<paramref name="limb"/>; null: the whole patient) the item would
        /// treat is on the watch list and minor by its trend (<see cref="Watch.MinorNow"/>: below the level where it turns
        /// harmful, not rising or getting there soon, no unless, not stalled). Nothing it treats there: not minor (it is
        /// a step towards something else, or a mod's own use), so the reserve doesn't keep it.
        /// </summary>
        internal static bool MinorHere(CharacterHealth health, Limb limb, Identifier item)
        {
            if (health == null) { return false; }
            bool any = false;
            foreach (var a in Present(health, limb))
            {
                if (!Counted(a) || !Treats(item, a)) { continue; }
                if (WatchRow(a.Identifier) is not Watch.Row row || !Watch.MinorNow(health.Character, a, row)) { return false; }
                any = true;
            }
            return any;
        }
    }
}
