// Split from BloodBank.Drawing.cs in 2.25.1 (400 lines), when the players who could give are asked one after the other.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The blood bank and the players: who may be asked to give, who could draw it, and the question.</summary>
    internal static partial class BloodBank
    {
        /// <summary>
        /// A player who may be asked to give: aboard our sub, fit to give (<see cref="WhyNotBody"/>), and someone can draw it
        /// safely (<see cref="SafeDrawer"/>).
        /// </summary>
        private static bool Askable(Character c) =>
            Players.Able(c) && HomeScope.IsAtHome(c) && WhyNotBody(c) == null && SafeDrawer(c) != null;

        /// <summary>
        /// Who could draw this player's blood with a sure Neurotrauma check (medical 30 or more, the user's skill: below it
        /// the draw may be 40, from 38 its model ends in cardiac arrest): the player themselves, else another player aboard;
        /// null: nobody (then they aren't asked).
        /// </summary>
        private static Character SafeDrawer(Character player)
        {
            if (player.GetSkillLevel(MedicalSkill) >= DrawerSkill) { return player; }
            return Players.NearestAble(player.WorldPosition, c => c != player && HomeScope.IsAtHome(c) && c.GetSkillLevel(MedicalSkill) >= DrawerSkill);
        }

        /// <summary>2.25.1: a player who was asked has this long (s) before the next one who could give is asked.</summary>
        private const double AskNextAfter = 60.0;

        /// <summary>
        /// Asks the players who could give one after the other, the best first: the next one only when the last gave no answer
        /// (no blood) for <see cref="AskNextAfter"/> s. Before, only the first of the list was ever asked.
        /// </summary>
        private static void AskNext(IEnumerable<(Character Donor, string Type)> could, string forWhat, double now)
        {
            var list = could.ToList();
            if (list.Any(x => asked.TryGetValue(x.Donor, out double at) && now - at < AskNextAfter)) { return; }
            foreach (var (donor, type) in list)
            {
                if (asked.TryGetValue(donor, out double last) && now - last < Settings.Cooldown) { continue; }
                Ask(donor, type, forWhat, now);
                if (asked.TryGetValue(donor, out double at) && at == now) { return; }
            }
        }

        /// <summary>
        /// Asks a player on the radio to give, drawn by themselves or (below medical 30) by another player who has it; at most
        /// every &lt;BloodBank cooldown&gt; seconds each. Nobody draws a player's blood on their own.
        /// </summary>
        private static void Ask(Character player, string type, string forWhat, double now)
        {
            if (asked.TryGetValue(player, out double last) && now - last < Settings.Cooldown) { return; }
            var medic = Character.CharacterList.FirstOrDefault(c => c.IsMedic && Config.IsManagedBot(c) && WorldState.IsAvailable(c));
            if (medic == null || SafeDrawer(player) is not Character drawer) { return; }
            // 2.22.2 §20.3 (nobedcall): no instruction to a player who is away, under attack or just hit.
            if (Surgery.Untimely(player, now)) { Speech.CountUntimely(); return; }
            asked[player] = now;
            Log.Line($"[CWP 血庫] 問玩家 {player.Name}（{BloodTypes.Display(type)}）願不願意捐血：{forWhat}" +
                $"{(drawer == player ? "（自己抽）" : $"（{player.Name} 醫療不到 {DrawerSkill:0}，請 {drawer.Name} 幫他抽）")}（不會自動抽玩家的血）", Color.LightBlue);
            string how = drawer == player ? "願意的話自己用一個空血袋抽一袋，抽完交給我。"
                : $"你的醫療不到 {DrawerSkill:0}，自己抽可能抽到 40，會有危險；願意的話請{drawer.DisplayName}用空血袋幫你抽一袋，抽完交給我。";
            Speech.Say(medic, Talk.Help, Topic.Medic, $"{player.DisplayName}，{forWhat}缺{BloodTypes.Display(type)}的血。{how}", $"cwpbloodask{player.ID}", Settings.Cooldown);
        }
    }
}
