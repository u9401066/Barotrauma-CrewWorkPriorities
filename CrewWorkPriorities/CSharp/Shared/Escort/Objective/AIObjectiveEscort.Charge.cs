// 2.25.1 (several players): whom an escort is with, when the order can't say it any more. A campaign save restores orders before
// the players have characters, so the giver is empty then; vanilla keeps his id in the bot's saved order data (Ref:
// CharacterInfo.SaveOrders / LoadOrders "ordergiver" = CharacterInfo.GetIdentifier(), v1.15.40.0), which finds him among several
// players. A player who respawned has a new character: his client leads to it.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Whom this escort is with: found again after a load or a respawn (2.25.1).</summary>
    internal sealed partial class AIObjectiveEscort
    {
        /// <summary>After this long (s) without the saved giver the nearest player is taken, and it is said.</summary>
        private const double GuessAfter = 45.0;

        private double resolveRetry;
        private double resolveSince = double.NaN;
        /// <summary>The name of the client playing the charge (null: a bot, single player, or never seen).</summary>
        private string chargeClient;

        /// <summary>
        /// Finds the charge of an order restored by a campaign save. Single player: the controlled character; multiplayer: the
        /// only player on the bot's team, else the one whose id the save has, else (after <see cref="GuessAfter"/> s) the nearest.
        /// </summary>
        private void ResolveCharge(double now)
        {
            if (double.IsNaN(resolveSince)) { resolveSince = now; }
            Character found = null;
            bool guessed = false;
            if (GameMain.NetworkMember == null) { found = Character.Controlled; }
            else
            {
                var players = Character.CharacterList.Where(c => Players.Present(c) && c.TeamID == character.TeamID).ToList();
                if (players.Count == 1) { found = players[0]; }
                else if (players.Count > 1)
                {
                    int giver = SavedGiver();
                    found = players.FirstOrDefault(c => c.Info != null && giver != 0 && c.Info.GetIdentifier() == giver);
                    if (found == null && now - resolveSince >= GuessAfter)
                    {
                        found = players.OrderBy(c => Vector2.DistanceSquared(c.WorldPosition, character.WorldPosition)).First();
                        guessed = true;
                    }
                }
            }
            if (found == null || found == character || found.TeamID != character.TeamID) { return; }
            Charge = found;
            Escort.Log(character, $"找回陪同對象：{found.Name}（{Escort.RoleName(Role)}{(guessed ? "，存檔沒寫是誰下的令，跟最近的玩家" : "")}）");
            if (guessed)
            {
                Speech.Say(character, Talk.Report, Topic.Escort, Lines.Get("escort.guessed", "[player]，我接著陪你出艙；不是你的話，請原本的人重新下令。", ("player", found.DisplayName)), $"cwpescortguess{character.ID}", 60f);
            }
        }

        /// <summary>The id of who gave the escort order, from the bot's saved orders (0: none written).</summary>
        private int SavedGiver() =>
            character.Info?.OrderData?.Elements().FirstOrDefault(e => e.GetAttributeIdentifier("id", Identifier.Empty) == Escort.OrderId)?.GetAttributeInt("ordergiver", 0) ?? 0;

        /// <summary>The charge died: the same player's new character once he has one (true: found, the escort goes on with it).</summary>
        private bool FollowRespawn()
        {
            if (chargeClient == null || Compat.CharacterOf(chargeClient) is not Character again || again == Charge || !Players.Present(again) || again.TeamID != character.TeamID) { return false; }
            Escort.Log(character, $"陪同對象 {chargeClient} 換了新角色 {again.Name} → 繼續陪同");
            Charge = again;
            return true;
        }
    }
}
