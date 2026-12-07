using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The pure part of 自動判讀 (2.20.5): an item described by plain data (what each of its status effects does to whom,
    /// when, for how long and under which conditions) and the verdict on it, kept apart so that the self-test can check
    /// the rule on made-up items that mirror real ones. Vanilla's own declarations are on the scale of what a successful
    /// use takes away in total (a bandage: bleeding 1.5 a second for 20 s, declared 30; Plastiseal 4 × 10, declared 40)
    /// and declare harms as negative values the same way (morphine's overdose), so a derived value sits next to a declared
    /// one as if the author had written it.
    /// </summary>
    internal static partial class Derivation
    {
        /// <summary>When vanilla's Item.ApplyTreatment applies an effect: always (OnUse, OnTreatment), on success, on failure.</summary>
        internal enum When { Use, Success, Failure }

        /// <summary>Whether an effect's conditions hold on a human crewmate being treated: always, never, or the code can't tell.</summary>
        internal enum Holds { Always, Never, Unknown }

        /// <summary>What an added affliction is: a harm, a temporary buff (a stimulant's haste), or a protection (a resistance).</summary>
        internal enum Kind { Harm, Buff, Protection }

        /// <summary>A use is refused when its harm is at least this share of what it takes away ("an injury of similar size").</summary>
        internal const float HarmShare = 0.5f;
        /// <summary>A harm that never wears off by itself (organ damage under some mods, a gene) counts this many times.</summary>
        internal const float LastingWeight = 2f;
        /// <summary>The highest derived value: vanilla's and the mods' declarations stay within 100.</summary>
        internal const float MaxEffect = 100f;

        /// <summary>One affliction an effect adds: strength (per second with a duration), its chance, and what it is.</summary>
        internal sealed class Added
        {
            public Identifier Id;
            public float Amount, Probability = 1f;
            public Kind Kind;
            /// <summary>Never goes down by itself (no negative strength change, and no mod's code drives it).</summary>
            public bool Lasting;
            /// <summary>Defined by some enabled package (else the game drops the effect).</summary>
            public bool Known = true;
        }

        /// <summary>One affliction (by identifier or type) an effect reduces, per second with a duration.</summary>
        internal sealed class Reduced
        {
            public Identifier Key;
            public float Amount;
            /// <summary>Some affliction a human can have (not a buff) has this identifier or type.</summary>
            public bool Known = true;
        }

        /// <summary>One status effect as the health interface applies it.</summary>
        internal sealed class Effect
        {
            public When When;
            /// <summary>Reaches the patient (UseTarget, the limb used on, Character with UseTarget, nearby characters).</summary>
            public bool Patient;
            /// <summary>Reaches the patient only through the limb it is used on: what is on no limb is out of its reach.</summary>
            public bool LimbOnly;
            /// <summary>Reaches whoever uses it (Character without UseTarget: vanilla then targets the user).</summary>
            public bool User;
            public Holds Holds;
            /// <summary>Seconds; 0: the amounts apply once.</summary>
            public float Duration;
            public readonly List<Reduced> Reduces = new List<Reduced>();
            public readonly List<Added> Adds = new List<Added>();
        }

        /// <summary>An item as far as using it on someone goes.</summary>
        internal sealed class Input
        {
            public bool HealthInterface = true, Medicine = true, Weapon, Explosive, Poison, NeedsContained, CodeDriven;
            /// <summary>The hardest skill its effect-carrying components check (empty: none).</summary>
            public Identifier Skill = Identifier.Empty;
            public float SkillLevel;
            /// <summary>The most skills one of those components checks (vanilla's roll averages them).</summary>
            public int Skills;
            public readonly List<Effect> Effects = new List<Effect>();
        }

        /// <summary>The verdict: whether bots may use it, why, and what it treats on vanilla's suitability scale.</summary>
        internal sealed class Result
        {
            public bool Used;
            public string Why = "";
            /// <summary>Per affliction identifier or type: positive what it takes away (capped), negative what it adds.</summary>
            public readonly Dictionary<Identifier, float> Treats = new Dictionary<Identifier, float>();
            /// <summary>Keys reached only through the limb it is used on (only an affliction on a limb counts for them).</summary>
            public readonly HashSet<Identifier> LimbOnly = new HashSet<Identifier>();
            /// <summary>What it adds that harms, expected totals (chance included).</summary>
            public readonly Dictionary<Identifier, float> Harms = new Dictionary<Identifier, float>();
            /// <summary>"medical:40": only someone with it uses the item (with it, vanilla's roll always succeeds).</summary>
            public string Skill = "";
            public float Benefit, Harm, Buffs;
            /// <summary>What a failed use does instead (never by the bots CWP lets use it, which all have the skill).</summary>
            public float FailureBenefit, FailureHarm;
        }

        /// <summary>
        /// The verdict on one item. Refused, in this order: Neurotrauma runs code for it (its definition doesn't say what
        /// happens), the health interface can't use it (vanilla's rescue applies items only through Item.ApplyTreatment),
        /// a weapon, an explosive, a poison, it has to hold something first, a component checks several skills (the skill
        /// gate keeps one: vanilla's DegreeOfSuccess averages them, so passing one doesn't make it sure), it only changes itself, it only reaches its
        /// user (a drink, a snack), it reduces nothing a crewmate can have or only under conditions the code can't tell, it
        /// leaves a state that never wears off (a husk symbiosis), it is mainly a buff (a stimulant), or its harm is at
        /// least <see cref="HarmShare"/> of what it takes away (a lasting harm counting <see cref="LastingWeight"/> times).
        /// Food, plants and seeds aren't medicine even when they ease something (a seaweed that gives air). Counted for a
        /// use by someone with the skill: OnSuccess, OnUse and OnTreatment. Checked by cwp:selftest.
        /// </summary>
        internal static Result Derive(Input item)
        {
            var r = new Result { Skill = item.Skill.IsEmpty || item.SkillLevel <= 0f ? "" : $"{item.Skill}:{item.SkillLevel:0}" };
            string refused = item.CodeDriven ? "Neurotrauma 用程式處理這個物品，物品的定義看不出實際效果"
                : !item.HealthInterface ? "不能在健康介面用（bot 急救只會用健康介面能用的物品）"
                : item.Weapon ? "武器"
                : item.Explosive ? "爆裂物"
                : item.Poison ? "標成毒物"
                : !item.Medicine ? "不是醫療用品（沒有 medical、chem、syringe 標籤，也不在醫療類：食物、植物、種子）"
                : item.NeedsContained ? "要先裝東西才有作用"
                : item.Skills > 1 ? "要好幾種技能（原版的檢定取平均，只看一種技能保證不了成功，失敗會傷人）"
                : null;
            if (refused != null) { return Refuse(r, refused); }
            var applied = item.Effects.Where(e => e.When != When.Failure && e.Holds != Holds.Never).ToList();
            if (!applied.Any(e => e.Patient || e.User)) { return Refuse(r, "只改物品自己的狀態，對人沒有作用"); }
            if (!applied.Any(e => e.Patient)) { return Refuse(r, "只作用在使用的人自己身上（拿來用在病人身上沒有效果）"); }
            bool conditional = false;
            var whole = new HashSet<Identifier>();
            var lasting = new List<Identifier>();
            foreach (var e in applied.Where(e => e.Patient))
            {
                float scale = Scale(e);
                foreach (var cut in e.Reduces)
                {
                    if (!cut.Known || cut.Amount <= 0f) { continue; }
                    if (e.Holds == Holds.Unknown)
                    {
                        conditional = true;
                        continue;
                    }
                    r.Treats[cut.Key] = r.Treats.GetValueOrDefault(cut.Key) + cut.Amount * scale;
                    if (!e.LimbOnly) { whole.Add(cut.Key); }
                }
                foreach (var add in e.Adds)
                {
                    if (!add.Known || add.Amount <= 0f) { continue; }
                    float total = add.Amount * scale * Math.Clamp(add.Probability, 0f, 1f);
                    if (add.Kind != Kind.Harm && add.Lasting && !lasting.Contains(add.Id)) { lasting.Add(add.Id); }
                    if (add.Kind == Kind.Buff) { r.Buffs += total; }
                    if (add.Kind != Kind.Harm) { continue; }
                    r.Harms[add.Id] = r.Harms.GetValueOrDefault(add.Id) + total;
                    r.Harm += total * (add.Lasting ? LastingWeight : 1f);
                }
            }
            foreach (var key in r.Treats.Keys.Where(k => !whole.Contains(k))) { r.LimbOnly.Add(key); }
            r.Benefit = r.Treats.Values.Sum();
            (r.FailureBenefit, r.FailureHarm) = Totals(item.Effects.Where(e => e.When == When.Failure && e.Patient && e.Holds != Holds.Never));
            if (r.Benefit <= 0f) { return Refuse(r, conditional ? "要程式判斷不了的條件才有作用" : "不降任何船員會有的病症"); }
            if (lasting.Count > 0) { return Refuse(r, $"會留下不會自己退的狀態（{string.Join("、", lasting)}）"); }
            if (r.Buffs > r.Benefit) { return Refuse(r, "主要是增益（興奮劑之類），不是治療"); }
            if (r.Harm >= HarmShare * r.Benefit) { return Refuse(r, "副作用和它治的差不多或更多"); }
            foreach (var key in r.Treats.Keys.ToList()) { r.Treats[key] = Math.Min(r.Treats[key], MaxEffect); }
            foreach (var (id, harm) in r.Harms) { r.Treats[id] = r.Treats.GetValueOrDefault(id) - Math.Min(harm, MaxEffect); }
            r.Used = true;
            r.Why = "依物品自己的效果推得";
            return r;
        }

        /// <summary>An effect's amounts apply once, or every second of its duration.</summary>
        private static float Scale(Effect e) => e.Duration > 0f ? e.Duration : 1f;

        /// <summary>What these effects take away and add that harms, in total.</summary>
        private static (float Benefit, float Harm) Totals(IEnumerable<Effect> effects)
        {
            float benefit = 0f, harm = 0f;
            foreach (var e in effects)
            {
                float scale = Scale(e);
                benefit += e.Reduces.Where(c => c.Known && c.Amount > 0f).Sum(c => c.Amount * scale);
                harm += e.Adds.Where(a => a.Known && a.Kind == Kind.Harm && a.Amount > 0f).Sum(a => a.Amount * scale * Math.Clamp(a.Probability, 0f, 1f));
            }
            return (benefit, harm);
        }

        private static Result Refuse(Result r, string why)
        {
            r.Used = false;
            r.Why = why;
            r.Treats.Clear();
            r.LimbOnly.Clear();
            return r;
        }

        /// <summary>
        /// How one &lt;Conditional&gt; attribute stands for a human crewmate being treated: the target is a human
        /// (ishuman, speciesname, entitytype, isdead); or it tests an affliction the item itself reduces, which is there
        /// when a bot uses it (it is only offered for what it treats): a test for its presence (gt or gte up to 1, or
        /// lt or lte from <see cref="UsualMax"/>: below the maximum) holds, one for its absence (lte 0, eq 0, lt 1: Artifacts
        /// and Ruins Enhanced's cures hurt the organs only when given to someone who isn't infected) never does. A threshold
        /// in between (lt 75, gt 30) depends on how strong it is when given, which the derived entry doesn't know (a cure
        /// under "lt 75" offered at 80 does nothing): the code can't tell, as for anything else (a skill, the item's own
        /// state, another affliction). Vanilla tests the conditions when an effect is applied, before any delay. Checked by cwp:selftest.
        /// </summary>
        internal static Holds Conditional(string name, string value, ICollection<Identifier> reduced)
        {
            name = (name ?? "").Trim().ToLowerInvariant();
            var (op, operand) = Split(value);
            bool equal = op is "eq" or "equals" or "";
            bool negated = op is "neq" or "notequals" or "!equals";
            switch (name)
            {
                case "ishuman":
                    return Truth(equal, negated, operand, "true");
                case "isdead":
                    return Truth(equal, negated, operand, "false");
                case "speciesname":
                    return Truth(equal, negated, operand, "human");
                case "entitytype":
                    return Truth(equal, negated, operand, "character");
            }
            if (!reduced.Contains(name.ToIdentifier()) || op is not ("gt" or "gte" or "lt" or "lte" or "eq" or "")) { return Holds.Unknown; }
            float.TryParse(operand, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float level);
            bool absent = (op is "lte" or "eq" or "" && level <= 0f) || (op == "lt" && level <= 1f);
            if (absent) { return Holds.Never; }
            bool present = (op is "gt" or "gte" && level <= 1f) || (op is "lt" or "lte" && level >= UsualMax);
            return present ? Holds.Always : Holds.Unknown;
        }

        /// <summary>An affliction's usual maximum strength: "lt 100" holds for all of it.</summary>
        internal const float UsualMax = 100f;

        /// <summary>
        /// Up to which strength an affliction goes away by itself, from its own definition's effects (Min, Max, strength
        /// change a second) as vanilla's GetActiveEffect picks them: the first range with Min &lt; strength ≤ Max, and
        /// above or between ranges the one with the highest Max below. From 0, through every range in a row that lowers
        /// it. 0: it doesn't at low strength; infinity: at every strength (Artifacts and Ruins Enhanced's artifact
        /// infection: −1 a second from 0 to 90 and no range above, so that one applies above 90 too). Checked by cwp:selftest.
        /// </summary>
        internal static float SelfHealsBelow(IReadOnlyList<(float Min, float Max, float Change)> effects)
        {
            float s = 0f;
            for (int guard = 0; guard <= 2 * effects.Count; guard++)
            {
                int active = -1;
                for (int i = 0; i < effects.Count && active < 0; i++) { if (effects[i].Min <= s && effects[i].Max > s) { active = i; } }
                if (active >= 0)
                {
                    if (effects[active].Change >= 0f) { break; }
                    s = effects[active].Max;
                    continue;
                }
                // Not covered: the range with the highest Max below applies, up to where the next range starts.
                var below = effects.Where(e => e.Max <= s).OrderByDescending(e => e.Max).Select(e => (float?)e.Change).FirstOrDefault();
                if (below == null || below.Value >= 0f) { break; }
                var next = effects.Where(e => e.Min > s).Select(e => (float?)e.Min).DefaultIfEmpty(null).Min();
                if (next == null) { return float.PositiveInfinity; }
                s = next.Value;
            }
            return s;
        }

        /// <summary>
        /// From which strength a derived item is used on an affliction: above where it heals by itself
        /// (<paramref name="healsBelow"/>, <see cref="SelfHealsBelow"/>) when that is above vanilla's treatment threshold;
        /// at or below it, 0 (vanilla's threshold waits already, and a lower from would make CWP treat earlier than
        /// vanilla). NaN: it heals by itself up to its maximum, so the item is never used on it (a 900-mark serum on an
        /// infection gone in 40 s). Checked by cwp:selftest.
        /// </summary>
        internal static float DerivedFrom(float healsBelow, float threshold, float maxStrength) =>
            healsBelow >= maxStrength ? float.NaN : healsBelow > threshold ? healsBelow + 0.01f : 0f;

        /// <summary>"gt 0" → (gt, 0); "true" → ("", true).</summary>
        private static (string Op, string Operand) Split(string value)
        {
            var parts = (value ?? "").Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 ? (parts[0], parts[1]) : ("", parts.Length == 1 ? parts[0] : "");
        }

        private static Holds Truth(bool equal, bool negated, string operand, string crewValue)
        {
            if (!equal && !negated) { return Holds.Unknown; }
            return (operand == crewValue) == equal ? Holds.Always : Holds.Never;
        }

        /// <summary>
        /// Several conditions on one effect: with "and" (vanilla's default) never if one never holds, unknown if one can't
        /// be told; with "or" always if one always holds, never if none can. Checked by cwp:selftest.
        /// </summary>
        internal static Holds Combine(IReadOnlyCollection<Holds> parts, bool or)
        {
            if (parts.Count == 0) { return Holds.Always; }
            if (or)
            {
                return parts.Contains(Holds.Always) ? Holds.Always : parts.All(p => p == Holds.Never) ? Holds.Never : Holds.Unknown;
            }
            return parts.Contains(Holds.Never) ? Holds.Never : parts.Contains(Holds.Unknown) ? Holds.Unknown : Holds.Always;
        }
    }
}
