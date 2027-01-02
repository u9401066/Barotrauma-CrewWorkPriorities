using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Short calls between crew sharing a firing lane. Neither a line nor its reply permits a shot.</summary>
    internal static partial class CloseCombat
    {
        private static void AskForLane(Character shooter, Character friend, Character enemy, bool duck, bool shiftShooter)
        {
            if (!Active || !Settings.Warn || !Speech.CanSpeak(shooter) || friend == null || friend == shooter) { return; }
            // Players already receive Hold's warning and always keep control of their movement.
            if (!Config.IsManagedBot(friend) || shooter.CurrentHull == null || friend.CurrentHull != shooter.CurrentHull) { return; }
            string words = shiftShooter
                ? Lines.Get("combat.lane.shift", "[name]，我換個角度掩護你！", ("name", friend.DisplayName))
                : duck ? Lines.Get("combat.lane.duck", "[name]，蹲低！你擋住我的射線了！", ("name", friend.DisplayName))
                : Lines.Get("combat.lane.behind", "[name]，退到我身後！我要開火！", ("name", friend.DisplayName));
            Speech.CombatCall(shooter, Topic.FriendlyFire, words, $"cwplanecall{friend.ID}", 5f, true,
                () => Active && Settings.Warn && ClearingFor(shooter, friend, enemy, duck, shiftShooter));
        }

        /// <summary>Called only after physical movement and a fresh clear line. The trigger still checks every shot.</summary>
        private static void LaneCleared(Character shooter, Character friend, Character enemy, bool duck, bool shiftShooter)
        {
            if (!Active || shooter == null || friend == null || enemy == null) { return; }
            var moved = shiftShooter ? shooter : friend;
            Journal.Note(Journal.Handover, Lines.Get("combat.lane.clear", "[name]已移位，[gunner]對[enemy]的射線已清空。",
                ("name", moved.Name), ("gunner", shooter.Name), ("enemy", enemy.DisplayName)));
        }
    }
}
