using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Check the actual cargo prompts against the chat reader without answering them or moving anything.</summary>
    internal static partial class DevTest
    {
        private static void CargoChatSmoke()
        {
            var bad = new List<string>();
            void Expect(string line, CargoSpace.Intent expected)
            {
                var found = CargoSpace.Read(line);
                if (found != expected) { bad.Add($"「{line}」→{found}（應為 {expected}）"); }
            }
            foreach (var line in new[] { "!cargo status", "!貨位 狀態", "!货位 状态" }) { Expect(line, CargoSpace.Intent.Status); }
            foreach (var line in new[] { "!cargo clear", "  !CARGO CLEAR ", "！貨位　清空", "!货位 清空" }) { Expect(line, CargoSpace.Intent.Clear); }
            foreach (var line in new[] { "!cargo skip", "!貨位 略過", "!货位 略过" }) { Expect(line, CargoSpace.Intent.Skip); }
            foreach (var line in new[] { "!cargo", "!cargo clear?", "!cargo clear !buy", "!貨位 清空 2", "!cargo clear\nskip", "!cargo skip clear" })
            {
                Expect(line, CargoSpace.Intent.Help);
            }
            foreach (var line in new[] { "!skip", "!bring cargo", "!cargoclear", "cargo clear", "Brady; !cargo clear", "不要 !貨位 清空" })
            {
                Expect(line, CargoSpace.Intent.None);
            }
            Check("貨位：只接受單獨的完整指令", bad.Count == 0, string.Join("；", bad));

            // Compare the words displayed to each player with what would actually be accepted in chat.
            foreach (var language in Lines.Shipped)
            {
                foreach (var id in new[] { "cargo.ask", "cargo.mission", "cargo.help" })
                {
                    string line = PhraseTexts.Line(id, language) ?? "";
                    bool Offers(CargoSpace.Intent action, params string[] words)
                    {
                        foreach (var word in words) { if (line.Contains(word) && CargoSpace.Read(word) == action) { return true; } }
                        return false;
                    }
                    Check($"貨位：{language} 的 {id} 能照著回答",
                        Offers(CargoSpace.Intent.Clear, "!cargo clear", "!貨位 清空", "!货位 清空")
                        && Offers(CargoSpace.Intent.Skip, "!cargo skip", "!貨位 略過", "!货位 略过")
                        && (id != "cargo.help" || Offers(CargoSpace.Intent.Status, "!cargo status", "!貨位 狀態", "!货位 状态")), line);
                }
            }
        }
    }
}
