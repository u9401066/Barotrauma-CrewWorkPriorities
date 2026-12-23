// 2.26.0 (package E, X2): old dressings. Neurotrauma slows a walker by a tenth for every limb with a bandage, clean or dirty, and by a
// fifth for a cast on a leg, and neither ever leaves by itself: after three evenings seven of ten bots walked 10 to 28 % slower for good.
// What a tool takes it takes whole (the shears cut bandage, tourniquet and cast of a limb at once), so what may stay on that limb decides.
// Pure: the afflictions, the tools and the holds are given (medical.xml, read by MedicalKnowledge.Dressings.cs).
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One affliction on a body: its id, its strength, the limb it is on (0: on none).</summary>
    internal readonly struct BodyMark
    {
        public readonly string Id;
        public readonly float Strength;
        public readonly int Limb;

        public BodyMark(string id, float strength, int limb)
        {
            Id = id;
            Strength = strength;
            Limb = limb;
        }
    }

    /// <summary>A dressing that gets old: from which strength on it is, and what under it still needs it (a wound under a bandage, the fracture under a cast).</summary>
    internal sealed class DressingKind
    {
        public string Id = "";
        /// <summary>Old from this strength on (a clean bandage never is: it is listed only so a tool may take it along).</summary>
        public float From;
        public string[] Under = Array.Empty<string>();
        /// <summary>The state a fresh one has (a clean bandage), when one with something under it is to be changed; empty: it stays.</summary>
        public string Fresh = "";
    }

    /// <summary>A tool that takes dressings off a limb, all of <see cref="Takes"/> at once; whoever has less than <see cref="Skill"/> may cut the patient.</summary>
    internal sealed class DressingTool
    {
        public string Item = "";
        public string[] Takes = Array.Empty<string>();
        public float Skill;
    }

    /// <summary>What a dressing holds: <see cref="For"/> does no harm (or heals) while one of <see cref="By"/> is on, on its limb or <see cref="Anywhere"/>.</summary>
    internal readonly struct DressingHold
    {
        public readonly string For;
        public readonly string[] By;
        public readonly bool Anywhere;

        public DressingHold(string what, string[] by, bool anywhere)
        {
            For = what;
            By = by;
            Anywhere = anywhere;
        }
    }

    /// <summary>One thing to do: <see cref="Dressing"/> comes off <see cref="Limb"/> with <see cref="Tool"/>, or (no tool) is changed for a fresh one.</summary>
    internal readonly struct DressingStep
    {
        public readonly int Limb;
        public readonly DressingKind Dressing;
        public readonly DressingTool Tool;

        public DressingStep(int limb, DressingKind dressing, DressingTool tool)
        {
            Limb = limb;
            Dressing = dressing;
            Tool = tool;
        }
    }

    /// <summary>Which old dressings come off, which are changed and which stay (2.26.0, X2).</summary>
    internal static class DressingRules
    {
        /// <summary>On at all (Neurotrauma asks from 0.1).</summary>
        private const float On = 0.1f;
        /// <summary>A wound weaker than this needs no bandage any more: it is gone before a bandage would be dirty again.</summary>
        private const float Wound = 1f;

        /// <summary>
        /// What to do about the old dressings of one body, limb by limb, into <paramref name="into"/>. A dressing comes off when nothing
        /// under it needs it and everything the tool takes along may go too; the last one that holds something anywhere on the body (broken
        /// ribs, a broken neck) stays, clean or dirty: a dirty one holds as well. One with a wound under it is changed.
        /// <paramref name="usable"/>: this caregiver has the tool and passes its check for sure. Returns the first limb whose dressing could
        /// come off if a tool were there (0: none).
        /// </summary>
        public static int Plan(List<BodyMark> marks, IReadOnlyList<int> limbs, IReadOnlyList<DressingKind> kinds, IReadOnlyList<DressingTool> tools,
            IReadOnlyList<DressingHold> holds, Func<DressingTool, bool> usable, List<DressingStep> into)
        {
            into.Clear();
            int lacking = 0;
            foreach (int limb in limbs)
            {
                DressingKind old = null, worn = null;
                foreach (var k in kinds)
                {
                    if (k.From <= 0f || Strength(marks, k.Id, limb) < Math.Max(k.From, On)) { continue; }
                    if (Needed(marks, k, limb)) { worn ??= k.Fresh.Length > 0 ? k : null; }
                    else { old ??= k; }
                }
                bool done = false;
                if (old != null)
                {
                    bool could = false;
                    foreach (var tool in tools)
                    {
                        if (!Has(tool.Takes, old.Id) || !MayTake(marks, kinds, holds, tool, limb)) { continue; }
                        could = true;
                        if (!usable(tool)) { continue; }
                        into.Add(new DressingStep(limb, old, tool));
                        // Off this limb now: what holds elsewhere is weighed without it on the next limb.
                        marks.RemoveAll(m => m.Limb == limb && Has(tool.Takes, m.Id));
                        done = true;
                        break;
                    }
                    if (could && !done && lacking == 0) { lacking = limb; }
                }
                if (!done && worn != null) { into.Add(new DressingStep(limb, worn, null)); }
            }
            return lacking;
        }

        /// <summary>A fresh dressing may go to an old wound: more of them aboard than there are crew members, so everybody could still get one in a fight.</summary>
        public static bool Spare(int aboard, int crew) => aboard > crew;

        /// <summary>Everything on that limb this tool takes may go: nothing under it needs it, and nothing it holds is let go. What no kind describes (a tourniquet) is never cut.</summary>
        private static bool MayTake(List<BodyMark> marks, IReadOnlyList<DressingKind> kinds, IReadOnlyList<DressingHold> holds, DressingTool tool, int limb)
        {
            foreach (var m in marks)
            {
                if (m.Limb != limb || m.Strength <= On || !Has(tool.Takes, m.Id)) { continue; }
                DressingKind kind = null;
                foreach (var k in kinds) { if (Same(k.Id, m.Id)) { kind = k; break; } }
                if (kind == null || Needed(marks, kind, limb)) { return false; }
            }
            foreach (var h in holds) { if (LetsGo(marks, h, tool, limb)) { return false; } }
            return true;
        }

        /// <summary>The tool would take the last thing that holds this off the body (or, for a hold on one limb, off that limb).</summary>
        private static bool LetsGo(List<BodyMark> marks, in DressingHold h, DressingTool tool, int limb)
        {
            bool there = false, taken = false, other = false;
            foreach (var m in marks)
            {
                if (m.Strength <= 0f) { continue; }
                if (Same(m.Id, h.For) && (h.Anywhere || m.Limb == limb || m.Limb == 0)) { there = true; }
                if (!Has(h.By, m.Id) || (!h.Anywhere && m.Limb != limb)) { continue; }
                if (m.Limb == limb && Has(tool.Takes, m.Id)) { taken = true; }
                else { other = true; }
            }
            return there && taken && !other;
        }

        /// <summary>Something under it on that limb still needs it.</summary>
        private static bool Needed(List<BodyMark> marks, DressingKind kind, int limb)
        {
            foreach (var m in marks) { if (m.Limb == limb && m.Strength >= Wound && Has(kind.Under, m.Id)) { return true; } }
            return false;
        }

        private static float Strength(List<BodyMark> marks, string id, int limb)
        {
            float best = 0f;
            foreach (var m in marks) { if (m.Limb == limb && m.Strength > best && Same(m.Id, id)) { best = m.Strength; } }
            return best;
        }

        private static bool Has(string[] ids, string id)
        {
            foreach (var i in ids) { if (Same(i, id)) { return true; } }
            return false;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
