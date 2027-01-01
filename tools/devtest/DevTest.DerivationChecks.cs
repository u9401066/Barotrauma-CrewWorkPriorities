using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.5's 自動判讀 (Derivation): the verdict on made-up items that mirror real ones (a
    /// bandage and an antibiotic glue as vanilla writes them, an opiate dart, a stimulant, a drink, a husk symbiosis
    /// syringe, a painkiller that is mostly a buff, holy water, a weapon, an item that has to be loaded, a plant, one
    /// that only acts under conditions), the harm boundary and the conditionals; in a round also that every used derived item is
    /// of the derived kind and never in the kit. All pure but the last.
    /// </summary>
    internal static partial class DevTest
    {
        private static Derivation.Effect Fx(Derivation.When when, string targets, float duration, string reduces = "", string adds = "", Derivation.Holds holds = Derivation.Holds.Always)
        {
            var t = targets.Split(',').Select(x => x.Trim().ToLowerInvariant()).ToList();
            bool useTarget = t.Contains("usetarget"), limb = t.Contains("limb"), character = t.Contains("character");
            var e = new Derivation.Effect
            {
                When = when, Duration = duration, Holds = holds,
                Patient = useTarget || limb, LimbOnly = limb && !useTarget, User = character && !useTarget,
            };
            foreach (var part in reduces.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                e.Reduces.Add(new Derivation.Reduced { Key = Id(kv[0]), Amount = float.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture), Known = kv[0] != "nothinghuman" });
            }
            // "organdamage=0.6", "haste=450:buff", "husksymbiosis=100:buff:lasting", "stabilozineeffect=2:protection"
            foreach (var part in adds.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var bits = part.Split(':');
                var kv = bits[0].Split('=');
                e.Adds.Add(new Derivation.Added
                {
                    Id = Id(kv[0]), Amount = float.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture),
                    Kind = bits.Contains("buff") ? Derivation.Kind.Buff : bits.Contains("protection") ? Derivation.Kind.Protection : Derivation.Kind.Harm,
                    Lasting = bits.Contains("lasting"),
                });
            }
            return e;
        }

        private static Derivation.Input Described(string skill, float level, params Derivation.Effect[] effects)
        {
            var input = new Derivation.Input { Skill = Id(skill), SkillLevel = level };
            input.Effects.AddRange(effects);
            return input;
        }

        private static float Got(Derivation.Result r, string key) => r.Treats.GetValueOrDefault(Id(key));

        private static void DerivationChecks()
        {
            var S = Derivation.When.Success;
            var F = Derivation.When.Failure;
            var U = Derivation.When.Use;

            // Vanilla's bandage as written (declared 30 / 15): OnSuccess on the limb, 20 s.
            var bandage = Derivation.Derive(Described("medical", 40f,
                Fx(S, "This, Limb", 20f, "bleeding=1.5;burn=0.75"), Fx(F, "This, Limb", 20f, "bleeding=1.125;burn=0.6")));
            Check("自動判讀：原版繃帶的寫法 → 出血 30、燒傷 15（和它的宣告一樣），只對部位上的，技能 medical:40，失敗時治 34.5",
                bandage.Used && Near(Got(bandage, "bleeding"), 30f, 0.01f) && Near(Got(bandage, "burn"), 15f, 0.01f) && bandage.LimbOnly.Contains(Id("bleeding")) &&
                bandage.Skill == "medical:40" && Near(bandage.FailureBenefit, 34.5f, 0.01f), $"{bandage.Why} {Got(bandage, "bleeding")} {Got(bandage, "burn")} {bandage.Skill} {bandage.FailureBenefit}");

            // Vanilla's antibiotic glue (declared 60 / 15 / 22.5, damage -3 for its organ damage).
            var glue = Derivation.Derive(Described("medical", 55f, Fx(S, "This, Limb", 2f, "bleeding=30;burn=7.5"), Fx(S, "This, Limb", 30f, "infection=0.75"),
                Fx(S, "This, Limb", 5f, "", "organdamage=0.6")));
            Check("自動判讀：原版抗菌膠的寫法 → 出血 60、燒傷 15、感染 22.5，器官損傷 −3（副作用小，照用）",
                glue.Used && Near(Got(glue, "bleeding"), 60f, 0.01f) && Near(Got(glue, "burn"), 15f, 0.01f) && Near(Got(glue, "infection"), 22.5f, 0.01f) && Near(Got(glue, "organdamage"), -3f, 0.01f),
                $"{glue.Why} {Got(glue, "infection")} {Got(glue, "organdamage")}");

            // EK's morphine dart numbers: 25 damage, 1 burn, 15 withdrawal against 15 hypoxia, 12.5 addiction, 10 overdose.
            var opiate = Derivation.Derive(Described("", 0f, Fx(S, "UseTarget", 10f, "damage=2.5;burn=0.1;opiatewithdrawal=1.5", "oxygenlow=1.5;opiateaddiction=1.25;opiateoverdose=1")));
            Check("自動判讀：治 41、加 37.5（缺氧、成癮、中毒）的鴉片類 → 不用（副作用和治的差不多）", !opiate.Used && Near(opiate.Harm, 37.5f, 0.01f) && Near(opiate.Benefit, 41f, 0.01f),
                $"{opiate.Why} 治 {opiate.Benefit} 傷 {opiate.Harm}");

            // Deep sea Warfare's enriched meth: oxygen 140, stun 43.75, withdrawal 105; haste 450 at once.
            var meth = Derivation.Derive(Described("medical", 35f, Fx(S, "UseTarget", 35f, "oxygenlow=4;stun=1.25;chemwithdrawal=3", "organdamage=0.6;chemaddiction=0.5"),
                Fx(S, "UseTarget", 0f, "", "haste=450:buff")));
            Check("自動判讀：興奮劑（增益 450 比治的 288.75 多）→ 不用", !meth.Used && Near(meth.Buffs, 450f, 0.01f) && Near(meth.Benefit, 288.75f, 0.01f), $"{meth.Why} 增益 {meth.Buffs} 治 {meth.Benefit}");

            var drink = Derivation.Derive(Described("", 0f, Fx(U, "Character", 0f, "damage=0.5;burn=0.5", "he-stuffed=0.25")));
            Check("自動判讀：只作用在使用者身上的點心（target=Character）→ 不用", !drink.Used && drink.Why.Contains("使用的人"), drink.Why);

            var symbiosis = Derivation.Derive(Described("", 0f, Fx(U, "UseTarget", 0f, "damage=100;burn=100;poison=100", "husksymbiosis=100:buff:lasting")));
            Check("自動判讀：治 300 但會留下不會退的共生狀態 → 不用", !symbiosis.Used && symbiosis.Why.Contains("husksymbiosis"), symbiosis.Why);

            var painkiller = Derivation.Derive(Described("", 0f, Fx(U, "UseTarget", 120f, "chemwithdrawal=1", "chemaddiction=0.06;sgt_painkiller=3.334:buff"),
                Fx(U, "UseTarget", 30f, "chemwithdrawal=1", "chemaddiction=0.55")));
            Check("自動判讀：主要是止痛增益（400）的止痛藥，只降戒斷 150 → 不用（可用 medical.xml 宣告）", !painkiller.Used && Near(painkiller.Benefit, 150f, 0.01f), $"{painkiller.Why} {painkiller.Buffs}");

            var water = Derivation.Derive(Described("", 0f, Fx(U, "UseTarget", 10f, "damage=0.5;burn=1;acidburn=1;nausea=1;drunk=1"), Fx(U, "UseTarget", 7.5f, "", "stabilozineeffect=2:protection")));
            Check("自動判讀：聖水（傷 5、燒傷 10…，加的是抗性）→ 用；全身都有效", water.Used && Near(Got(water, "burn"), 10f, 0.01f) && Near(Got(water, "damage"), 5f, 0.01f) && water.LimbOnly.Count == 0, water.Why);

            var weapon = Described("", 0f, Fx(S, "Limb", 0f, "bleeding=20"));
            weapon.Weapon = true;
            var loaded = Described("", 0f, Fx(S, "Limb", 0f, "bleeding=20"));
            loaded.NeedsContained = true;
            var unusable = Described("", 0f, Fx(S, "UseTarget", 0f, "bleeding=20"));
            unusable.HealthInterface = false;
            // Home and Harbor's bladder kelp gives air when eaten: a plant, not medicine.
            var kelp = Described("", 0f, Fx(U, "UseTarget", 20f, "oxygenlow=3"));
            kelp.Medicine = false;
            Check("自動判讀：武器、要先裝東西的、不能在健康介面用的、不是醫療用品的（給空氣的海帶）→ 不用",
                !Derivation.Derive(weapon).Used && !Derivation.Derive(loaded).Used && !Derivation.Derive(unusable).Used && !Derivation.Derive(kelp).Used,
                $"{Derivation.Derive(weapon).Why}／{Derivation.Derive(loaded).Why}／{Derivation.Derive(unusable).Why}／{Derivation.Derive(kelp).Why}");

            var conditional = Derivation.Derive(Described("", 0f, Fx(S, "UseTarget", 2.5f, "huskinfection=30", "", Derivation.Holds.Unknown)));
            var nothing = Derivation.Derive(Described("", 0f, Fx(S, "UseTarget", 0f, "nothinghuman=50")));
            var self = Derivation.Derive(Described("", 0f, Fx(S, "This", 0f)));
            Check("自動判讀：只在判斷不了的條件下才治、只降人不會有的、只改物品自己 → 不用",
                !conditional.Used && conditional.Why.Contains("條件") && !nothing.Used && nothing.Why.Contains("不降") && !self.Used && self.Why.Contains("物品自己"),
                $"{conditional.Why}／{nothing.Why}／{self.Why}");

            // The harm boundary: refused from half of what it takes away; a lasting harm counts twice.
            var at = Derivation.Derive(Described("", 0f, Fx(U, "UseTarget", 0f, "bleeding=40", "lacerations=20")));
            var below = Derivation.Derive(Described("", 0f, Fx(U, "UseTarget", 0f, "bleeding=40", "lacerations=19")));
            var lasting = Derivation.Derive(Described("", 0f, Fx(U, "UseTarget", 0f, "bleeding=40", "healdamage=10:lasting")));
            Check("自動判讀：治 40 加 20 → 不用；加 19 → 用（−19）；加 10 不會退的（算 20）→ 不用",
                !at.Used && below.Used && Near(Got(below, "lacerations"), -19f, 0.01f) && !lasting.Used && Near(lasting.Harm, 20f, 0.01f), $"{at.Why}／{below.Why}／{lasting.Harm}");

            var big = Derivation.Derive(Described("", 0f, Fx(U, "UseTarget", 35f, "poison=16")));
            Check("自動判讀：推得的值最多 100（560 → 100）", big.Used && Near(Got(big, "poison"), 100f, 0.01f), $"{Got(big, "poison")}");

            var reduced = new List<Identifier> { Id("huskinfection") };
            Check("自動判讀：條件（是人、不是某種生物、是角色、還活著、它治的病症有就算、要它沒有才算的永遠不會；技能、物品狀態判斷不了；不是人 → 永遠不會）",
                Derivation.Conditional("ishuman", "true", reduced) == Derivation.Holds.Always &&
                Derivation.Conditional("speciesname", "neq peanut", reduced) == Derivation.Holds.Always &&
                Derivation.Conditional("speciesname", "eq peanut", reduced) == Derivation.Holds.Never &&
                Derivation.Conditional("entitytype", "eq Character", reduced) == Derivation.Holds.Always &&
                Derivation.Conditional("isdead", "false", reduced) == Derivation.Holds.Always &&
                Derivation.Conditional("ishuman", "false", reduced) == Derivation.Holds.Never &&
                Derivation.Conditional("huskinfection", "lt 100", reduced) == Derivation.Holds.Always &&
                Derivation.Conditional("huskinfection", "lte 0", reduced) == Derivation.Holds.Never &&
                Derivation.Conditional("huskinfection", "lt 0.01", reduced) == Derivation.Holds.Never &&
                Derivation.Conditional("mechanical", "lt 40", reduced) == Derivation.Holds.Unknown &&
                Derivation.Conditional("condition", "lte 1", reduced) == Derivation.Holds.Unknown);
            Check("自動判讀：它治的病症的門檻條件（lt 75、gt 30）要看給藥時多強 → 判斷不了；gt 0、gte 1（有就算）→ 會",
                Derivation.Conditional("huskinfection", "lt 75", reduced) == Derivation.Holds.Unknown &&
                Derivation.Conditional("huskinfection", "gt 30", reduced) == Derivation.Holds.Unknown &&
                Derivation.Conditional("huskinfection", "gt 0", reduced) == Derivation.Holds.Always &&
                Derivation.Conditional("huskinfection", "gte 1", reduced) == Derivation.Holds.Always);
            var twoSkills = Described("medical", 64f, Fx(S, "UseTarget", 0f, "bleeding=40"));
            twoSkills.Skills = 2;
            var oneSkill = Described("medical", 64f, Fx(S, "UseTarget", 0f, "bleeding=40"));
            oneSkill.Skills = 1;
            Check("自動判讀：一個元件要兩種技能（醫療 64、武器 30）→ 不用（原版取平均）；一種 → 用",
                !Derivation.Derive(twoSkills).Used && Derivation.Derive(oneSkill).Used, Derivation.Derive(twoSkills).Why);

            // Afflictions that heal by themselves: (min, max, change a second) as in their definitions.
            var artifact = new List<(float, float, float)> { (0f, 90f, -1f) };
            var muting = new List<(float, float, float)> { (0f, 18f, -1f), (18f, 100f, 0.5f) };
            var growing = new List<(float, float, float)> { (0f, 100f, 0.2f) };
            var gap = new List<(float, float, float)> { (0f, 50f, -1f), (60f, 100f, 0.5f) };
            var chain = new List<(float, float, float)> { (0f, 20f, -0.5f), (20f, 40f, -0.2f), (40f, 100f, 0f) };
            Check("自動判讀：自己會退到哪裡（0–90 每秒 −1、上面沒有 → 全部都會退；0–18 退、上面長 → 18；一直長 → 0；0–50 退、60 起長 → 60；0–20、20–40 都退 → 40）",
                float.IsPositiveInfinity(Derivation.SelfHealsBelow(artifact)) && Derivation.SelfHealsBelow(muting) == 18f && Derivation.SelfHealsBelow(growing) == 0f &&
                Derivation.SelfHealsBelow(gap) == 60f && Derivation.SelfHealsBelow(chain) == 40f && Derivation.SelfHealsBelow(new List<(float, float, float)>()) == 0f,
                $"{Derivation.SelfHealsBelow(muting)}、{Derivation.SelfHealsBelow(gap)}、{Derivation.SelfHealsBelow(chain)}");
            float from18 = Derivation.DerivedFrom(18f, 10f, 100f), fromLow = Derivation.DerivedFrom(5f, 10f, 100f);
            Check("自動判讀：自己退到 18、原版門檻 10 → 18 以上才用；退到 5（門檻 10 本來就等）→ 照原版；全部都會退 → 不用",
                from18 > 18f && from18 < 18.1f && fromLow == 0f && float.IsNaN(Derivation.DerivedFrom(float.PositiveInfinity, 10f, 100f)) &&
                float.IsNaN(Derivation.DerivedFrom(100f, 10f, 100f)), $"{from18}、{fromLow}");
            var always = Derivation.Holds.Always;
            var never = Derivation.Holds.Never;
            var unknown = Derivation.Holds.Unknown;
            Check("自動判讀：多個條件（and：有一個不會就不會、有判斷不了的就判斷不了；or：有一個會就會；沒有條件 → 會）",
                Derivation.Combine(new[] { always, unknown }, false) == unknown && Derivation.Combine(new[] { always, never }, false) == never &&
                Derivation.Combine(new[] { never, always }, true) == always && Derivation.Combine(new[] { never, never }, true) == never &&
                Derivation.Combine(Array.Empty<Derivation.Holds>(), false) == always);

            // Compare the live rows with both the efficacy rank and the list of accepted inferred remedies.
            var used = MedicalKnowledge.DerivedItems.Where(d => d.Used).Select(d => d.Prefab.Identifier).ToList();
            var rows = MedicalKnowledge.Conditions.Values.SelectMany(c => c.Remedies).Where(r => r.Effect > 0f).ToList();
            var inferred = rows.Where(r => r.Source == MedicalKnowledge.Source.Derived).Select(r => r.Item).ToHashSet();
            var wrong = rows.Where(r => (r.Source == MedicalKnowledge.Source.Derived) !=
                (MedicalKnowledge.TreatmentOrigin(r.Item, r.For) == Efficacy.Origin.Derived)).Select(r => r.Item.Value).ToList();
            var kit = MedicalKnowledge.Kit().Select(k => k.Item).Where(used.Contains).Select(id => id.Value).ToList();
            Check("自動判讀：逐病症核對推斷與明示來源，推斷物品不進備藥", inferred.SetEquals(used) && wrong.Count == 0 && kit.Count == 0,
                $"用上 {used.Count} 種；{string.Join("、", wrong.Concat(kit).Take(8))}");
        }
    }
}
