// 2.21.0 minds (WP7): cwp_board who's mind column, and cwp_board minds / trait (round-only, nothing written to the save).
using Barotrauma;
using System;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The minds at the console: one line per bot's state, the round's strength and trait overrides.</summary>
    internal static partial class Minds
    {
        /// <summary>"膽小｜壓力 72 疲勞 35 士氣 55", plus the crewmate it trusts least when that is below -0.3.</summary>
        private static string WhoText(Character bot)
        {
            var mind = Of(bot);
            if (mind == null) { return ""; }
            var state = mind.State;
            string trait = TraitSource.NameOf(bot);
            if (trait.Length == 0) { trait = "無特質"; }
            if (!mind.Known && mind.Why.Length > 0) { trait += "（中性）"; }
            string text = $"{trait}｜壓力 {state.Stress:0} 疲勞 {state.Fatigue:0} 士氣 {state.Morale:0}";
            int worst = 0;
            float low = -0.3f;
            foreach (var pair in state.Trust)
            {
                if (pair.Value < low) { low = pair.Value; worst = pair.Key; }
            }
            if (worst != 0 && worst <= ushort.MaxValue && Entity.FindEntityByID((ushort)worst) is Character other)
            {
                text += $"｜對 {other.Name} 的信任 {low:0.#}";
            }
            return text;
        }

        /// <summary>For the smoke check: what a bot's mind resolved (its trait, known or not and why, the vector, vanilla's trait when the mind was made).</summary>
        internal static (string Trait, bool Known, string Why, TraitVector Vector, NPCPersonalityTrait Vanilla) Inspect(Character bot)
        {
            var mind = Of(bot);
            return mind == null ? ("", false, "不是受管理的 bot", TraitVector.Neutral, null) : (mind.Trait, mind.Known, mind.Why, mind.Vector, mind.Vanilla);
        }

        /// <summary>The minds' sub-commands: "minds" (status), "minds &lt;0..1&gt;", "minds clear", "trait &lt;name&gt; &lt;id|clear&gt;".</summary>
        private static string CommandText(string args)
        {
            var words = (args ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            if (words.Count > 0 && (words[0].Equals("minds", StringComparison.OrdinalIgnoreCase) || words[0].Equals("mind", StringComparison.OrdinalIgnoreCase)))
            {
                words.RemoveAt(0);
                return StrengthCommand(words.Count > 0 ? words[0] : null);
            }
            if (words.Count > 0 && words[0].Equals("trait", StringComparison.OrdinalIgnoreCase))
            {
                words.RemoveAt(0);
                return TraitCommand(words);
            }
            if (words.Count == 0) { return StrengthCommand(null); }
            if (words.Count == 1) { return StrengthCommand(words[0]); }
            return TraitCommand(words);
        }

        /// <summary>The round's strength (null: just the status).</summary>
        private static string StrengthCommand(string value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                if (value.Equals("clear", StringComparison.OrdinalIgnoreCase) || value.Equals("reset", StringComparison.OrdinalIgnoreCase))
                {
                    RoundStrength = float.NaN;
                }
                else if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v >= 0f && v <= 1f)
                {
                    RoundStrength = v;
                }
                else
                {
                    return "[CWP 心智] 用法：cwp_board minds <0..1|clear>（本回合有效，不寫入設定）";
                }
                RefreshStrength(Timing.TotalTime, true);
            }
            int bots = Roster.Hands;
            string round = float.IsNaN(RoundStrength) ? "" : $"，本回合覆寫 {RoundStrength:0.##}";
            string legacy = LegacyRound ? "（本回合回到 2.20.7：沒有性格）" : "";
            return $"[CWP 心智] 強度設定 {Settings.Strength:0.##}{round}{legacy} × 人少 {MindRules.Few(bots):0.##}（{bots} 個 bot）= {Strength:0.##}｜" +
                $"拒絕 {(Settings.Refuse ? "開" : "關")}｜命令回話 {(OrdersInCharacter ? "性格" : "原版")}\n{CostLine()}";
        }

        /// <summary>A round-only trait for one crew member ("clear" removes it); Info.PersonalityTrait is never written.</summary>
        private static string TraitCommand(System.Collections.Generic.List<string> words)
        {
            if (words.Count < 2) { return "[CWP 性格] 用法：cwp_board trait <名字> <特質|clear>（本回合有效，不改存檔）"; }
            string id = words[words.Count - 1];
            string name = string.Join(" ", words.Take(words.Count - 1));
            var who = Character.CharacterList.FirstOrDefault(c => c.IsHuman && c.IsOnPlayerTeam && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? Character.CharacterList.FirstOrDefault(c => c.IsHuman && c.IsOnPlayerTeam && c.Name != null && c.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
            if (who == null) { return $"[CWP 性格] 找不到船員「{name}」"; }
            if (id.Equals("clear", StringComparison.OrdinalIgnoreCase))
            {
                TraitSource.Override(who.Name, "");
                traitVersion++;
                Journal.Note(Journal.Trait, $"本回合覆寫取消：{who.Name} → {TraitSource.NameOf(who)}");
                return $"[CWP 性格] {who.Name} 回到自己的特質：{TraitSource.NameOf(who)}";
            }
            string known = TraitTable.Defaults.Keys.Concat(Settings.Traits.Keys).Concat(NPCPersonalityTrait.Traits.Select(t => t.Identifier.Value))
                .FirstOrDefault(k => k.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (known == null)
            {
                return $"[CWP 性格] 不認得的特質「{id}」（可用：{string.Join("、", TraitTable.Defaults.Keys)}）";
            }
            TraitSource.Override(who.Name, known);
            traitVersion++;
            string shown = TraitSource.NameOf(who);
            Journal.Note(Journal.Trait, $"本回合覆寫：{who.Name} → {shown}");
            return $"[CWP 性格] 本回合覆寫：{who.Name} → {shown}（不改存檔，下回合恢復）";
        }
    }
}
