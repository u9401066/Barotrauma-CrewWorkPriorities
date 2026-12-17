using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// How a medicine (2.20.5) or, since 2.22.1, any stock target or a player's order (StockTargets) that is short gets made
    /// from what is aboard, as pure rules over plain data so the
    /// self-test can run them on made-up recipes. Play 12-07: the medic radioed "船上沒有 Thiamine … 醫療加工台可做：碳×2
    /// （船上 20）、硫酸×1（船上 0）" and nothing else happened, while things that deconstruct into the acid lay in the
    /// cabinets. A plan is a list of steps, the first one to do now: an ingredient that is short is had by salvaging
    /// something expendable that deconstructs into it (the cheapest kind that stays above its keep count), else by
    /// making it first from what is aboard (one recipe down at most, <see cref="MaxDepth"/>); then the medicine. A
    /// recipe that needs its own output is never used and nothing being made is salvaged or made again further down,
    /// so a plan can't loop; and nothing is taken below its floor: what the kit keeps of itself, and the last units of
    /// an ingredient a more urgent medicine that can itself be made needs (<see cref="Reserve"/>). <see cref="MedicalCrafting"/> builds the data
    /// from the game and carries the steps out one at a time, planning again after each.
    /// </summary>
    internal static class CraftPlanner
    {
        /// <summary>The medicine itself is depth 1, an ingredient made for it depth 2; nothing is made for an ingredient's ingredient.</summary>
        internal const int MaxDepth = 2;
        /// <summary>Ways tried to fill one requirement before giving up (a recipe never asks for more of one thing).</summary>
        private const int MaxObtains = 8;

        /// <summary>One requirement of a recipe: this many of any of these items.</summary>
        internal sealed class Need
        {
            public Identifier[] Any;
            public int Count = 1;
        }

        internal sealed class Recipe
        {
            public Identifier Output;
            /// <summary>How many one batch makes.</summary>
            public int Amount = 1;
            public List<Need> Needs = new List<Need>();
            /// <summary>A fabricator aboard makes it for this crafter (the recipe known, the skill enough to finish in time).</summary>
            public bool Able = true;
            /// <summary>The game's recipe this stands for (null in the self-test).</summary>
            public object Tag;
        }

        /// <summary>One kind of expendable item aboard and what deconstructing one gives.</summary>
        internal sealed class Source
        {
            public Identifier Item;
            public Dictionary<Identifier, int> Yields = new Dictionary<Identifier, int>();
            /// <summary>What one is worth (the cheapest kind goes first).</summary>
            public float Value;
            /// <summary>How many of the kind stay aboard whatever is short.</summary>
            public int Keep;
            /// <summary>How many of the kind are aboard at all, and how many of those may be salvaged now.</summary>
            public int Aboard = int.MaxValue, Count = int.MaxValue;
        }

        internal enum StepKind { Salvage, Craft }

        internal sealed class Step
        {
            public StepKind Kind;
            /// <summary>What is deconstructed, or what is made.</summary>
            public Identifier Item;
            /// <summary>Salvage: the ingredient it is deconstructed for.</summary>
            public Identifier Makes;
            public Recipe Recipe;
            public Source Source;
        }

        /// <summary>Why an ingredient couldn't be had.</summary>
        internal enum Lack { None, Kept, Loop }

        internal sealed class Plan
        {
            /// <summary>What to do, in order; the last step makes the medicine. Empty: it can't be made from what is aboard.</summary>
            public readonly List<Step> Steps = new List<Step>();
            /// <summary>What stopped the first recipe that a fabricator aboard makes: the ingredient and why.</summary>
            public readonly List<(Identifier Item, Lack Why)> Missing = new List<(Identifier, Lack)>();
            /// <summary>No fabricator aboard makes it for this crafter (no recipe, not learnt, too little skill).</summary>
            public bool NoMaker;
            public bool Ok => Steps.Count > 0;
            /// <summary>More than the batch itself: something is salvaged or made first.</summary>
            public bool Indirect => Steps.Count > 1;
        }

        /// <summary>What is aboard and what may be done with it.</summary>
        internal sealed class World
        {
            public Dictionary<Identifier, List<Recipe>> Recipes = new Dictionary<Identifier, List<Recipe>>();
            public List<Source> Sources = new List<Source>();
            /// <summary>Usable ones aboard, by item.</summary>
            public Dictionary<Identifier, int> Have = new Dictionary<Identifier, int>();
            /// <summary>How many of an item must stay aboard (not listed: none).</summary>
            public Dictionary<Identifier, int> Floor = new Dictionary<Identifier, int>();
            public bool Chains = true, Salvage = true;
        }

        /// <summary>
        /// How urgent a medicine is (pure): one a patient needs now comes before any that is only short, and of two the
        /// one further below its wanted count (as a share of that count) first. Checked by cwp:selftest.
        /// </summary>
        internal static float Urgency(int need, int have, bool patient) =>
            (patient ? 2f : 0f) + (need <= 0 ? 0f : Math.Clamp((need - have) / (float)need, 0f, 1f));

        /// <summary>
        /// What a medicine must leave alone (pure): of each ingredient, the most a single batch of any more urgent
        /// medicine that is still short needs, by the recipe its own plan ends with. One as urgent or less reserves
        /// nothing, and neither does one that can't be made from what is aboard (review of 2.20.5: thiamine at 0 of 2,
        /// lacking an acid nothing aboard gives, held the last two carbon for good, and a medicine that only needed one
        /// carbon was "kept for something else" every five minutes). Checked by cwp:selftest.
        /// </summary>
        internal static Dictionary<Identifier, int> Reserve(float urgency, IEnumerable<(float Urgency, Plan Plan)> others)
        {
            var reserve = new Dictionary<Identifier, int>();
            foreach (var (theirs, plan) in others)
            {
                if (theirs <= urgency || plan == null || !plan.Ok) { continue; }
                foreach (var need in plan.Steps[plan.Steps.Count - 1].Recipe.Needs)
                {
                    foreach (var id in need.Any) { reserve[id] = Math.Max(reserve.GetValueOrDefault(id), need.Count); }
                }
            }
            return reserve;
        }

        /// <summary>The plan for one medicine (pure). Checked by cwp:selftest.</summary>
        internal static Plan Make(Identifier target, World w)
        {
            var plan = new Plan();
            var stock = new Dictionary<Identifier, int>(w.Have);
            if (!Build(target, 1, w, stock, new Dictionary<Identifier, int>(), new HashSet<Identifier>(), plan.Steps, plan)) { plan.Steps.Clear(); }
            return plan;
        }

        /// <summary>
        /// Adds the steps that make one batch of <paramref name="item"/> and books what they use and give; nothing is
        /// changed when no recipe works out.
        /// </summary>
        private static bool Build(Identifier item, int depth, World w, Dictionary<Identifier, int> stock, Dictionary<Identifier, int> used,
            HashSet<Identifier> making, List<Step> steps, Plan plan)
        {
            var recipes = w.Recipes.TryGetValue(item, out var known) ? known.Where(r => r.Able).ToList() : new List<Recipe>();
            if (depth == 1 && recipes.Count == 0) { plan.NoMaker = true; }
            making.Add(item);
            try
            {
                bool first = true;
                foreach (var recipe in recipes)
                {
                    // Only the first recipe's shortfall is reported: the others are alternatives to it.
                    bool report = depth == 1 && first;
                    first = false;
                    if (recipe.Needs.Any(n => n.Any.Contains(item)))
                    {
                        if (report) { plan.Missing.Add((item, Lack.Loop)); }
                        continue;
                    }
                    var trial = new Dictionary<Identifier, int>(stock);
                    var trialUsed = new Dictionary<Identifier, int>(used);
                    var trialSteps = new List<Step>();
                    bool ok = true;
                    foreach (var need in recipe.Needs)
                    {
                        int left = need.Count - Take(need, need.Count, trial, w);
                        for (int tries = 0; left > 0 && tries < MaxObtains; tries++)
                        {
                            if (!Obtain(need, depth, w, trial, trialUsed, making, trialSteps, plan)) { break; }
                            int got = Take(need, left, trial, w);
                            // Made or salvaged, and still nothing to take: all of it is kept for something else.
                            if (got == 0) { break; }
                            left -= got;
                        }
                        if (left <= 0) { continue; }
                        ok = false;
                        if (report) { plan.Missing.Add((need.Any[0], need.Any.Any(id => trial.GetValueOrDefault(id) > 0 || Blocked(id, w, trialUsed)) ? Lack.Kept : Lack.None)); }
                    }
                    if (!ok) { continue; }
                    Copy(trial, stock);
                    Copy(trialUsed, used);
                    steps.AddRange(trialSteps);
                    steps.Add(new Step { Kind = StepKind.Craft, Item = item, Recipe = recipe });
                    stock[item] = stock.GetValueOrDefault(item) + recipe.Amount;
                    return true;
                }
                return false;
            }
            finally { making.Remove(item); }
        }

        /// <summary>Takes up to <paramref name="count"/> of what the requirement accepts, never below an item's floor.</summary>
        private static int Take(Need need, int count, Dictionary<Identifier, int> stock, World w)
        {
            int taken = 0;
            foreach (var id in need.Any)
            {
                int n = Math.Min(count - taken, Math.Max(0, stock.GetValueOrDefault(id) - w.Floor.GetValueOrDefault(id)));
                if (n <= 0) { continue; }
                stock[id] = stock.GetValueOrDefault(id) - n;
                taken += n;
            }
            return taken;
        }

        /// <summary>
        /// One more way to have what a requirement accepts: something expendable salvaged (junk before materials), else
        /// the ingredient made one recipe down.
        /// </summary>
        private static bool Obtain(Need need, int depth, World w, Dictionary<Identifier, int> stock, Dictionary<Identifier, int> used,
            HashSet<Identifier> making, List<Step> steps, Plan plan)
        {
            if (w.Salvage)
            {
                Source best = null;
                Identifier makes = default;
                int most = 0;
                foreach (var source in w.Sources)
                {
                    if (making.Contains(source.Item) || Left(source, w, used) <= 0) { continue; }
                    foreach (var id in need.Any)
                    {
                        int yield = source.Yields.GetValueOrDefault(id);
                        if (yield <= 0 || (best != null && (source.Value > best.Value || (source.Value == best.Value && yield <= most)))) { continue; }
                        (best, makes, most) = (source, id, yield);
                    }
                }
                if (best != null)
                {
                    used[best.Item] = used.GetValueOrDefault(best.Item) + 1;
                    if (stock.GetValueOrDefault(best.Item) > 0) { stock[best.Item]--; }
                    foreach (var (id, n) in best.Yields) { stock[id] = stock.GetValueOrDefault(id) + n; }
                    steps.Add(new Step { Kind = StepKind.Salvage, Item = best.Item, Makes = makes, Source = best });
                    return true;
                }
            }
            if (!w.Chains || depth >= MaxDepth) { return false; }
            foreach (var id in need.Any)
            {
                if (!making.Contains(id) && Build(id, depth + 1, w, stock, used, making, steps, plan)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// How many more of a kind may be salvaged: those that may be taken, and never below the kind's keep count or
        /// the floor of the item itself (the last one a more urgent medicine needs as an ingredient).
        /// </summary>
        private static int Left(Source source, World w, Dictionary<Identifier, int> used)
        {
            int taken = used.GetValueOrDefault(source.Item);
            int kept = Math.Max(source.Keep, w.Floor.GetValueOrDefault(source.Item));
            if (kept == int.MaxValue) { return 0; }
            int spare = source.Aboard == int.MaxValue ? int.MaxValue : source.Aboard - taken - kept;
            return Math.Min(source.Count == int.MaxValue ? int.MaxValue : source.Count - taken, spare);
        }

        /// <summary>Something aboard deconstructs into it, but every one is kept (its keep count, a floor).</summary>
        private static bool Blocked(Identifier id, World w, Dictionary<Identifier, int> used) =>
            w.Salvage && w.Sources.Any(s => s.Yields.GetValueOrDefault(id) > 0 && s.Aboard > 0 && Left(s, w, used) <= 0);

        private static void Copy(Dictionary<Identifier, int> from, Dictionary<Identifier, int> to)
        {
            to.Clear();
            foreach (var (id, n) in from) { to[id] = n; }
        }

        /// <summary>
        /// The plan in words (pure): "拿 Y 去拆出 Z，再合成", "先做 Z，再合成", or "材料都有" when only the batch itself
        /// is left. Checked by cwp:selftest.
        /// </summary>
        internal static string Describe(Plan plan, Func<Identifier, string> name)
        {
            if (!plan.Ok) { return null; }
            if (!plan.Indirect) { return "材料都有"; }
            var parts = plan.Steps.Take(plan.Steps.Count - 1).Select(s => s.Kind == StepKind.Salvage ? $"拿{name(s.Item)}去拆出{name(s.Makes)}" : $"先做{name(s.Item)}").Distinct();
            return $"{string.Join("，", parts)}，再合成";
        }

        /// <summary>
        /// Why there is no plan, in words (pure): what is short, and what is aboard but kept. <paramref name="crafter"/>: who
        /// would make it, for the "no maker" case (the medic's medicine by default; 2.22.1's stock targets: "在家的人").
        /// </summary>
        internal static string DescribeLack(Plan plan, Func<Identifier, string> name, string crafter = "醫官")
        {
            if (plan.Ok) { return null; }
            if (plan.NoMaker) { return $"船上的製造機做不出來（沒有那種製造機、沒學配方，或{crafter}的技能差太多）"; }
            var parts = plan.Missing.Select(m => m.Why switch
            {
                Lack.Kept => $"{name(m.Item)}（船上的要留著）",
                Lack.Loop => $"{name(m.Item)}（配方要用它自己）",
                _ => name(m.Item),
            }).Distinct().Take(3).ToList();
            return parts.Count == 0 ? "材料不夠" : $"缺{string.Join("、", parts)}";
        }
    }
}
